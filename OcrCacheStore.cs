using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using Microsoft.Data.Sqlite;

namespace ImgSeek
{
    public sealed record WordBox(string Text, double X, double Y, double W, double H);

    public sealed record CacheStats(int IndexedCount, long DbSizeBytes, string DbPath);

    public sealed record CachedSearchHit(string FilePath, string Text, string WordsJson, long MtimeTicks, double Rank);

    /// <summary>
    /// Thread-safe local SQLite + FTS5 trigram store for OCR text, word bounding boxes, and recent folders.
    /// </summary>
    public sealed class OcrCacheStore
    {
        private static readonly Lazy<OcrCacheStore> _instance = new(() => new OcrCacheStore());
        public static OcrCacheStore Instance => _instance.Value;

        private readonly object _lock = new();
        private readonly string _dbPath;
        private readonly string _connectionString;

        private OcrCacheStore()
        {
            string appData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            if (string.IsNullOrWhiteSpace(appData))
            {
                appData = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".local", "share");
            }
            string dir = Path.Combine(appData, "ImgSeek");
            Directory.CreateDirectory(dir);
            _dbPath = Path.Combine(dir, "index.db");
            _connectionString = $"Data Source={_dbPath};Cache=Shared";
            InitializeSchema();
        }

        private void InitializeSchema()
        {
            lock (_lock)
            {
                using var conn = new SqliteConnection(_connectionString);
                conn.Open();
                using var cmd = conn.CreateCommand();
                cmd.CommandText = @"
                    PRAGMA journal_mode = WAL;
                    CREATE TABLE IF NOT EXISTS ocr_cache (
                        id INTEGER PRIMARY KEY AUTOINCREMENT,
                        path TEXT NOT NULL,
                        lang TEXT NOT NULL,
                        size INTEGER NOT NULL,
                        mtime_ticks INTEGER NOT NULL,
                        text TEXT NOT NULL,
                        words_json TEXT NOT NULL DEFAULT '[]',
                        updated_utc INTEGER NOT NULL,
                        UNIQUE(path, lang)
                    );
                    CREATE TABLE IF NOT EXISTS recent_folders (
                        folder TEXT PRIMARY KEY,
                        last_used_utc INTEGER NOT NULL
                    );
                    CREATE VIRTUAL TABLE IF NOT EXISTS ocr_fts USING fts5(
                        path UNINDEXED,
                        text,
                        tokenize='trigram'
                    );";
                cmd.ExecuteNonQuery();

                // Migrate older v3.1.0 databases that lacked id / words_json
                try
                {
                    using var alter = conn.CreateCommand();
                    alter.CommandText = "ALTER TABLE ocr_cache ADD COLUMN words_json TEXT NOT NULL DEFAULT '[]';";
                    alter.ExecuteNonQuery();
                }
                catch { /* column already exists */ }
            }
        }

        public bool TryGetOcrEntry(string fullPath, string langKey, long size, long mtimeTicks, out string text, out string wordsJson)
        {
            lock (_lock)
            {
                using var conn = new SqliteConnection(_connectionString);
                conn.Open();
                using var cmd = conn.CreateCommand();
                cmd.CommandText = @"
                    SELECT text, words_json FROM ocr_cache
                    WHERE path = $path AND lang = $lang AND size = $size AND mtime_ticks = $mtime
                    LIMIT 1;";
                cmd.Parameters.AddWithValue("$path", fullPath);
                cmd.Parameters.AddWithValue("$lang", langKey);
                cmd.Parameters.AddWithValue("$size", size);
                cmd.Parameters.AddWithValue("$mtime", mtimeTicks);
                using var reader = cmd.ExecuteReader();
                if (reader.Read())
                {
                    text = reader.GetString(0);
                    wordsJson = reader.IsDBNull(1) ? "[]" : reader.GetString(1);
                    return true;
                }
            }
            text = "";
            wordsJson = "[]";
            return false;
        }

        public void UpsertOcrEntry(string fullPath, string langKey, long size, long mtimeTicks, string text, List<WordBox> wordBoxes)
        {
            string wordsJson = wordBoxes.Count > 0 ? JsonSerializer.Serialize(wordBoxes) : "[]";
            lock (_lock)
            {
                using var conn = new SqliteConnection(_connectionString);
                conn.Open();
                using var tx = conn.BeginTransaction();

                using (var cmd = conn.CreateCommand())
                {
                    cmd.Transaction = tx;
                    cmd.CommandText = @"
                        INSERT INTO ocr_cache (path, lang, size, mtime_ticks, text, words_json, updated_utc)
                        VALUES ($path, $lang, $size, $mtime, $text, $words, $ts)
                        ON CONFLICT(path, lang) DO UPDATE SET
                            size = excluded.size,
                            mtime_ticks = excluded.mtime_ticks,
                            text = excluded.text,
                            words_json = excluded.words_json,
                            updated_utc = excluded.updated_utc;";
                    cmd.Parameters.AddWithValue("$path", fullPath);
                    cmd.Parameters.AddWithValue("$lang", langKey);
                    cmd.Parameters.AddWithValue("$size", size);
                    cmd.Parameters.AddWithValue("$mtime", mtimeTicks);
                    cmd.Parameters.AddWithValue("$text", text);
                    cmd.Parameters.AddWithValue("$words", wordsJson);
                    cmd.Parameters.AddWithValue("$ts", DateTimeOffset.UtcNow.ToUnixTimeSeconds());
                    cmd.ExecuteNonQuery();
                }

                using (var del = conn.CreateCommand())
                {
                    del.Transaction = tx;
                    del.CommandText = "DELETE FROM ocr_fts WHERE path = $path;";
                    del.Parameters.AddWithValue("$path", fullPath);
                    del.ExecuteNonQuery();
                }

                if (!string.IsNullOrWhiteSpace(text))
                {
                    using var ins = conn.CreateCommand();
                    ins.Transaction = tx;
                    ins.CommandText = "INSERT INTO ocr_fts (path, text) VALUES ($path, $text);";
                    ins.Parameters.AddWithValue("$path", fullPath);
                    ins.Parameters.AddWithValue("$text", text);
                    ins.ExecuteNonQuery();
                }

                tx.Commit();
            }
        }

        public List<CachedSearchHit> QueryFts(string[] folderPrefixes, string token, int limit = 500)
        {
            var hits = new List<CachedSearchHit>();
            if (string.IsNullOrWhiteSpace(token)) return hits;

            lock (_lock)
            {
                using var conn = new SqliteConnection(_connectionString);
                conn.Open();
                using var cmd = conn.CreateCommand();

                // Trigram FTS5 works best with >=3 chars; fall back to LIKE for 1-2 char queries
                if (token.Length >= 3)
                {
                    string escaped = "\"" + token.Replace("\"", "\"\"") + "\"";
                    cmd.CommandText = @"
                        SELECT c.path, c.text, c.words_json, c.mtime_ticks, bm25(ocr_fts) AS rank
                        FROM ocr_fts
                        JOIN ocr_cache c ON c.path = ocr_fts.path
                        WHERE ocr_fts MATCH $q
                        ORDER BY rank
                        LIMIT $lim;";
                    cmd.Parameters.AddWithValue("$q", escaped);
                }
                else
                {
                    cmd.CommandText = @"
                        SELECT path, text, words_json, mtime_ticks, 0.0 AS rank
                        FROM ocr_cache
                        WHERE instr(lower(text), lower($raw)) > 0
                        LIMIT $lim;";
                    cmd.Parameters.AddWithValue("$raw", token);
                }
                cmd.Parameters.AddWithValue("$lim", limit);

                using var reader = cmd.ExecuteReader();
                while (reader.Read())
                {
                    string path = reader.GetString(0);
                    if (folderPrefixes.Length > 0)
                    {
                        bool inFolder = false;
                        foreach (var prefix in folderPrefixes)
                        {
                            if (path.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                            {
                                inFolder = true;
                                break;
                            }
                        }
                        if (!inFolder) continue;
                    }
                    hits.Add(new CachedSearchHit(
                        path,
                        reader.GetString(1),
                        reader.IsDBNull(2) ? "[]" : reader.GetString(2),
                        reader.GetInt64(3),
                        reader.GetDouble(4)
                    ));
                }
            }
            return hits;
        }

        public CacheStats GetStats()
        {
            lock (_lock)
            {
                using var conn = new SqliteConnection(_connectionString);
                conn.Open();
                using var cmd = conn.CreateCommand();
                cmd.CommandText = "SELECT COUNT(*) FROM ocr_cache;";
                int count = Convert.ToInt32(cmd.ExecuteScalar());
                long bytes = File.Exists(_dbPath) ? new FileInfo(_dbPath).Length : 0;
                return new CacheStats(count, bytes, _dbPath);
            }
        }

        public int PruneMissingFiles()
        {
            var missing = new List<string>();
            lock (_lock)
            {
                using var conn = new SqliteConnection(_connectionString);
                conn.Open();
                using (var cmd = conn.CreateCommand())
                {
                    cmd.CommandText = "SELECT DISTINCT path FROM ocr_cache;";
                    using var reader = cmd.ExecuteReader();
                    while (reader.Read())
                    {
                        string p = reader.GetString(0);
                        if (!File.Exists(p)) missing.Add(p);
                    }
                }

                if (missing.Count == 0) return 0;

                using var tx = conn.BeginTransaction();
                foreach (var p in missing)
                {
                    using var d1 = conn.CreateCommand();
                    d1.Transaction = tx;
                    d1.CommandText = "DELETE FROM ocr_cache WHERE path = $p;";
                    d1.Parameters.AddWithValue("$p", p);
                    d1.ExecuteNonQuery();

                    using var d2 = conn.CreateCommand();
                    d2.Transaction = tx;
                    d2.CommandText = "DELETE FROM ocr_fts WHERE path = $p;";
                    d2.Parameters.AddWithValue("$p", p);
                    d2.ExecuteNonQuery();
                }
                tx.Commit();
            }
            return missing.Count;
        }

        public void ClearCache()
        {
            lock (_lock)
            {
                using var conn = new SqliteConnection(_connectionString);
                conn.Open();
                using var cmd = conn.CreateCommand();
                cmd.CommandText = "DELETE FROM ocr_cache; DELETE FROM ocr_fts; VACUUM;";
                cmd.ExecuteNonQuery();
            }
        }

        public void RecordRecentFolder(string folderInput)
        {
            if (string.IsNullOrWhiteSpace(folderInput)) return;
            lock (_lock)
            {
                using var conn = new SqliteConnection(_connectionString);
                conn.Open();
                using var cmd = conn.CreateCommand();
                cmd.CommandText = @"
                    INSERT INTO recent_folders (folder, last_used_utc)
                    VALUES ($folder, $ts)
                    ON CONFLICT(folder) DO UPDATE SET last_used_utc = excluded.last_used_utc;";
                cmd.Parameters.AddWithValue("$folder", folderInput.Trim());
                cmd.Parameters.AddWithValue("$ts", DateTimeOffset.UtcNow.ToUnixTimeSeconds());
                cmd.ExecuteNonQuery();
            }
        }

        public List<string> GetRecentFolders(int limit = 5)
        {
            var list = new List<string>();
            lock (_lock)
            {
                using var conn = new SqliteConnection(_connectionString);
                conn.Open();
                using var cmd = conn.CreateCommand();
                cmd.CommandText = "SELECT folder FROM recent_folders ORDER BY last_used_utc DESC LIMIT $lim;";
                cmd.Parameters.AddWithValue("$lim", limit);
                using var reader = cmd.ExecuteReader();
                while (reader.Read()) list.Add(reader.GetString(0));
            }
            return list;
        }
    }
}
