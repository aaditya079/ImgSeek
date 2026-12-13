using System;
using System.Collections.Generic;
using System.IO;
using Microsoft.Data.Sqlite;

namespace ImgSeek
{
    /// <summary>
    /// Thread-safe local SQLite cache for OCR text and recent folder history.
    /// </summary>
    public sealed class OcrCacheStore
    {
        private static readonly Lazy<OcrCacheStore> _instance = new(() => new OcrCacheStore());
        public static OcrCacheStore Instance => _instance.Value;

        private readonly object _lock = new();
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
            string dbPath = Path.Combine(dir, "index.db");
            _connectionString = $"Data Source={dbPath};Cache=Shared";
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
                        path TEXT NOT NULL,
                        lang TEXT NOT NULL,
                        size INTEGER NOT NULL,
                        mtime_ticks INTEGER NOT NULL,
                        text TEXT NOT NULL,
                        updated_utc INTEGER NOT NULL,
                        PRIMARY KEY (path, lang)
                    );
                    CREATE TABLE IF NOT EXISTS recent_folders (
                        folder TEXT PRIMARY KEY,
                        last_used_utc INTEGER NOT NULL
                    );";
                cmd.ExecuteNonQuery();
            }
        }

        public bool TryGetOcrText(string fullPath, string langKey, long size, long mtimeTicks, out string text)
        {
            lock (_lock)
            {
                using var conn = new SqliteConnection(_connectionString);
                conn.Open();
                using var cmd = conn.CreateCommand();
                cmd.CommandText = @"
                    SELECT text FROM ocr_cache
                    WHERE path = $path AND lang = $lang AND size = $size AND mtime_ticks = $mtime
                    LIMIT 1;";
                cmd.Parameters.AddWithValue("$path", fullPath);
                cmd.Parameters.AddWithValue("$lang", langKey);
                cmd.Parameters.AddWithValue("$size", size);
                cmd.Parameters.AddWithValue("$mtime", mtimeTicks);
                var result = cmd.ExecuteScalar();
                if (result is string s)
                {
                    text = s;
                    return true;
                }
            }
            text = "";
            return false;
        }

        public void UpsertOcrText(string fullPath, string langKey, long size, long mtimeTicks, string text)
        {
            lock (_lock)
            {
                using var conn = new SqliteConnection(_connectionString);
                conn.Open();
                using var cmd = conn.CreateCommand();
                cmd.CommandText = @"
                    INSERT INTO ocr_cache (path, lang, size, mtime_ticks, text, updated_utc)
                    VALUES ($path, $lang, $size, $mtime, $text, $ts)
                    ON CONFLICT(path, lang) DO UPDATE SET
                        size = excluded.size,
                        mtime_ticks = excluded.mtime_ticks,
                        text = excluded.text,
                        updated_utc = excluded.updated_utc;";
                cmd.Parameters.AddWithValue("$path", fullPath);
                cmd.Parameters.AddWithValue("$lang", langKey);
                cmd.Parameters.AddWithValue("$size", size);
                cmd.Parameters.AddWithValue("$mtime", mtimeTicks);
                cmd.Parameters.AddWithValue("$text", text);
                cmd.Parameters.AddWithValue("$ts", DateTimeOffset.UtcNow.ToUnixTimeSeconds());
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
                while (reader.Read())
                {
                    list.Add(reader.GetString(0));
                }
            }
            return list;
        }
    }
}
