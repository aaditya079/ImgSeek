// reze ma queen 🥀
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
#if WINDOWS
using Windows.Data.Pdf;
using Windows.Graphics.Imaging;
using Windows.Media.Ocr;
using Windows.Storage;
using Windows.Storage.Streams;
#endif

namespace ImgSeek
{
    public class ScanProgress
    {
        public int Current { get; set; }
        public int Total { get; set; }
        public string CurrentFile { get; set; } = "";
        public bool IsMatch { get; set; }
        public string? MatchPath { get; set; }
        public string? ErrorMessage { get; set; }
    }

    public sealed record ScanMatch(string FilePath, string Snippet, List<WordBox> MatchedBoxes, long MtimeTicks = 0, double Rank = 0);

    public class ScanOptions
    {
        public bool CaseSensitive { get; set; }
        public bool UseRegex { get; set; }
        public string? LanguageTag { get; set; }
        public int MaxDegreeOfParallelism { get; set; } = Environment.ProcessorCount;
        public bool MatchAllKeywords { get; set; }
        public bool BypassCache { get; set; }
    }

    public static class OcrScannerCore
    {
        public static readonly HashSet<string> SupportedExtensions = new(StringComparer.OrdinalIgnoreCase)
            { ".png", ".jpg", ".jpeg", ".webp", ".bmp", ".pdf" };

        private static readonly HashSet<string> IgnoredDirNames = new(StringComparer.OrdinalIgnoreCase)
            { ".git", "node_modules", "bin", "obj", ".vs", "__pycache__" };

        private static List<(string Label, string[] Terms)> ParseQueryClauses(string searchTerm, bool matchAllKeywords)
        {
            var rawClauses = searchTerm.Split(new[] { ';', ',' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            var clauses = new List<(string Label, string[] Terms)>();

            if (matchAllKeywords)
            {
                var allTerms = new List<string>();
                foreach (var rc in rawClauses)
                {
                    foreach (var t in rc.Split('&', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
                        allTerms.Add(t);
                }
                if (allTerms.Count > 0)
                    clauses.Add((string.Join(" & ", allTerms), allTerms.ToArray()));
                return clauses;
            }

            foreach (var rc in rawClauses)
            {
                var subTerms = rc.Split('&', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
                if (subTerms.Length > 0)
                    clauses.Add((string.Join(" & ", subTerms), subTerms));
            }
            return clauses;
        }

        private static string ExtractSnippet(string text, int matchIndex, int matchLength, int radius = 48)
        {
            if (string.IsNullOrEmpty(text) || matchIndex < 0) return "";
            int lo = Math.Max(0, matchIndex - radius);
            int hi = Math.Min(text.Length, matchIndex + matchLength + radius);
            string raw = Regex.Replace(text.Substring(lo, hi - lo), @"\s+", " ").Trim();
            if (lo > 0) raw = "…" + raw;
            if (hi < text.Length) raw += "…";
            return raw;
        }

        private static List<WordBox> FilterMatchedWordBoxes(string wordsJson, string[] terms, bool caseSensitive, Regex? regex)
        {
            var matched = new List<WordBox>();
            if (string.IsNullOrWhiteSpace(wordsJson) || wordsJson == "[]") return matched;

            try
            {
                var all = JsonSerializer.Deserialize<List<WordBox>>(wordsJson);
                if (all == null) return matched;
                var cmp = caseSensitive ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase;

                foreach (var wb in all)
                {
                    if (regex != null)
                    {
                        if (regex.IsMatch(wb.Text)) matched.Add(wb);
                        continue;
                    }
                    foreach (var t in terms)
                    {
                        if (wb.Text.Contains(t, cmp) || t.Contains(wb.Text, cmp))
                        {
                            matched.Add(wb);
                            break;
                        }
                    }
                }
            }
            catch { }
            return matched;
        }

        private static IEnumerable<string> EnumerateSupportedFiles(string rootDir, CancellationToken ct)
        {
            var stack = new Stack<string>();
            stack.Push(rootDir);
            while (stack.Count > 0)
            {
                ct.ThrowIfCancellationRequested();
                string dir = stack.Pop();

                string[] files;
                try { files = Directory.GetFiles(dir); }
                catch { continue; }

                foreach (var f in files)
                {
                    ct.ThrowIfCancellationRequested();
                    if (SupportedExtensions.Contains(Path.GetExtension(f)))
                        yield return f;
                }

                string[] subDirs;
                try { subDirs = Directory.GetDirectories(dir); }
                catch { continue; }

                foreach (var sd in subDirs)
                {
                    string name = Path.GetFileName(sd);
                    if (!IgnoredDirNames.Contains(name))
                        stack.Push(sd);
                }
            }
        }

        public static Dictionary<string, List<ScanMatch>> SearchCachedInstant(
            string folderInput,
            string searchTerm,
            ScanOptions options)
        {
            var results = new Dictionary<string, List<ScanMatch>>(StringComparer.OrdinalIgnoreCase);
            if (string.IsNullOrWhiteSpace(searchTerm) || options.UseRegex) return results;

            var dirs = folderInput.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            var clauses = ParseQueryClauses(searchTerm, options.MatchAllKeywords);
            var cmp = options.CaseSensitive ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase;

            foreach (var (label, subTerms) in clauses)
            {
                if (subTerms.Length == 0) continue;
                var candidates = OcrCacheStore.Instance.QueryFts(dirs, subTerms[0], 500);
                var list = new List<ScanMatch>();
                foreach (var c in candidates)
                {
                    if (!File.Exists(c.FilePath)) continue;
                    bool allMatch = true;
                    int firstIdx = -1;
                    int firstLen = 0;
                    foreach (var kw in subTerms)
                    {
                        int idx = c.Text.IndexOf(kw, cmp);
                        if (idx < 0) { allMatch = false; break; }
                        if (firstIdx < 0) { firstIdx = idx; firstLen = kw.Length; }
                    }
                    if (!allMatch) continue;

                    string snip = ExtractSnippet(c.Text, firstIdx, firstLen);
                    var boxes = FilterMatchedWordBoxes(c.WordsJson, subTerms, options.CaseSensitive, null);
                    list.Add(new ScanMatch(c.FilePath, snip, boxes, c.MtimeTicks, c.Rank));
                }
                if (list.Count > 0) results[label] = list;
            }
            return results;
        }

        public static async Task IndexSingleFileAsync(string fullPath, string? languageTag, CancellationToken ct)
        {
            if (!File.Exists(fullPath) || !SupportedExtensions.Contains(Path.GetExtension(fullPath))) return;
            string langKey = string.IsNullOrWhiteSpace(languageTag) ? "default" : languageTag.Trim();
            var fi = new FileInfo(fullPath);

            if (OcrCacheStore.Instance.TryGetOcrEntry(fullPath, langKey, fi.Length, fi.LastWriteTimeUtc.Ticks, out _, out _))
                return;

            var (text, boxes) = Path.GetExtension(fullPath).Equals(".pdf", StringComparison.OrdinalIgnoreCase)
                ? (await ExtractPdfTextAsync(fullPath, languageTag, ct), new List<WordBox>())
                : await RecognizeTextWithBoxesAsync(fullPath, languageTag, ct);

            OcrCacheStore.Instance.UpsertOcrEntry(fullPath, langKey, fi.Length, fi.LastWriteTimeUtc.Ticks, text, boxes);
        }

        public static async Task<Dictionary<string, List<string>>> RunScanAsync(
            string imageDir,
            string searchTerm,
            ScanOptions options,
            IProgress<ScanProgress> progress,
            CancellationToken cancellationToken)
        {
            var detailed = await RunScanWithSnippetsAsync(imageDir, searchTerm, options, progress, cancellationToken);
            var flat = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
            foreach (var kvp in detailed)
            {
                var paths = new List<string>(kvp.Value.Count);
                foreach (var m in kvp.Value) paths.Add(m.FilePath);
                flat[kvp.Key] = paths;
            }
            return flat;
        }

        public static async Task<Dictionary<string, List<ScanMatch>>> RunScanWithSnippetsAsync(
            string imageDir,
            string searchTerm,
            ScanOptions options,
            IProgress<ScanProgress> progress,
            CancellationToken cancellationToken)
        {
            // reze ma queen 🥀
            var matches = new Dictionary<string, List<ScanMatch>>(StringComparer.OrdinalIgnoreCase);
            var clauses = options.UseRegex
                ? new List<(string Label, string[] Terms)>()
                : ParseQueryClauses(searchTerm, options.MatchAllKeywords);

            if (options.UseRegex)
            {
                matches[searchTerm] = new List<ScanMatch>();
            }
            else
            {
                foreach (var (label, _) in clauses)
                {
                    if (!matches.ContainsKey(label))
                        matches[label] = new List<ScanMatch>();
                }
            }

            var allImages = new List<string>();
            var dirs = imageDir.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

            foreach (var dir in dirs)
            {
                if (!Directory.Exists(dir))
                    throw new DirectoryNotFoundException($"Directory not found: {dir}");

                allImages.AddRange(EnumerateSupportedFiles(dir, cancellationToken));
            }

            if (allImages.Count == 0) return matches;

            Regex? regex = null;
            if (options.UseRegex)
            {
                var regexOptions = options.CaseSensitive ? RegexOptions.None : RegexOptions.IgnoreCase;
                regex = new Regex(searchTerm, regexOptions, TimeSpan.FromMilliseconds(500));
            }

            int current = 0;
            int total = allImages.Count;
            string langKey = string.IsNullOrWhiteSpace(options.LanguageTag) ? "default" : options.LanguageTag.Trim();

            // reze ma queen 🥀
            int dop = options.MaxDegreeOfParallelism > 0 ? options.MaxDegreeOfParallelism : Environment.ProcessorCount;
            using var semaphore = new SemaphoreSlim(dop);
            var tasks = new List<Task>();

            foreach (var imgPath in allImages)
            {
                cancellationToken.ThrowIfCancellationRequested();

                tasks.Add(Task.Run(async () =>
                {
                    await semaphore.WaitAsync(cancellationToken);
                    try
                    {
                        cancellationToken.ThrowIfCancellationRequested();
                        int thisIndex = Interlocked.Increment(ref current);
                        string name = Path.GetFileName(imgPath);

                        progress.Report(new ScanProgress { Current = thisIndex, Total = total, CurrentFile = name });

                        string fullPath = Path.GetFullPath(imgPath);
                        var fi = new FileInfo(fullPath);
                        string ocrText;
                        string wordsJson;

                        if (!options.BypassCache && OcrCacheStore.Instance.TryGetOcrEntry(fullPath, langKey, fi.Length, fi.LastWriteTimeUtc.Ticks, out string cachedText, out string cachedWords))
                        {
                            ocrText = cachedText;
                            wordsJson = cachedWords;
                        }
                        else
                        {
                            var (extracted, boxes) = Path.GetExtension(fullPath).Equals(".pdf", StringComparison.OrdinalIgnoreCase)
                                ? (await ExtractPdfTextAsync(fullPath, options.LanguageTag, cancellationToken), new List<WordBox>())
                                : await RecognizeTextWithBoxesAsync(fullPath, options.LanguageTag, cancellationToken);

                            ocrText = extracted;
                            wordsJson = boxes.Count > 0 ? JsonSerializer.Serialize(boxes) : "[]";
                            OcrCacheStore.Instance.UpsertOcrEntry(fullPath, langKey, fi.Length, fi.LastWriteTimeUtc.Ticks, ocrText, boxes);
                        }

                        // reze ma queen 🥀
                        if (options.UseRegex && regex != null)
                        {
                            var m = regex.Match(ocrText);
                            if (m.Success)
                            {
                                string snip = ExtractSnippet(ocrText, m.Index, m.Length);
                                var boxes = FilterMatchedWordBoxes(wordsJson, Array.Empty<string>(), options.CaseSensitive, regex);
                                lock (matches)
                                {
                                    if (!matches.ContainsKey(searchTerm))
                                        matches[searchTerm] = new List<ScanMatch>();
                                    matches[searchTerm].Add(new ScanMatch(fullPath, snip, boxes, fi.LastWriteTimeUtc.Ticks));
                                }
                                progress.Report(new ScanProgress { Current = thisIndex, Total = total, CurrentFile = name, IsMatch = true, MatchPath = fullPath });
                            }
                        }
                        else
                        {
                            bool matchedAny = false;
                            var comparison = options.CaseSensitive ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase;
                            foreach (var (label, subTerms) in clauses)
                            {
                                bool allSubMatch = true;
                                int firstIdx = -1;
                                int firstLen = 0;
                                foreach (var kw in subTerms)
                                {
                                    int idx = ocrText.IndexOf(kw, comparison);
                                    if (idx < 0) { allSubMatch = false; break; }
                                    if (firstIdx < 0) { firstIdx = idx; firstLen = kw.Length; }
                                }
                                if (allSubMatch)
                                {
                                    matchedAny = true;
                                    string snip = ExtractSnippet(ocrText, firstIdx, firstLen);
                                    var boxes = FilterMatchedWordBoxes(wordsJson, subTerms, options.CaseSensitive, null);
                                    lock (matches)
                                    {
                                        if (!matches.ContainsKey(label))
                                            matches[label] = new List<ScanMatch>();
                                        matches[label].Add(new ScanMatch(fullPath, snip, boxes, fi.LastWriteTimeUtc.Ticks));
                                    }
                                }
                            }
                            if (matchedAny)
                            {
                                progress.Report(new ScanProgress { Current = thisIndex, Total = total, CurrentFile = name, IsMatch = true, MatchPath = fullPath });
                            }
                        }
                    }
                    catch (Exception ex)
                    {
                        int thisIndex = Interlocked.CompareExchange(ref current, 0, 0);
                        string name = Path.GetFileName(imgPath);
                        progress.Report(new ScanProgress { Current = thisIndex, Total = total, CurrentFile = name, ErrorMessage = ex.Message });
                    }
                    finally
                    {
                        semaphore.Release();
                    }
                }, cancellationToken));
            }

            await Task.WhenAll(tasks);
            return matches;
        }

        private static async Task<string> ExtractPdfTextAsync(string fullPath, string? languageTag, CancellationToken ct)
        {
            var sb = new StringBuilder();
            try
            {
                using var doc = UglyToad.PdfPig.PdfDocument.Open(fullPath);
                foreach (var page in doc.GetPages())
                {
                    ct.ThrowIfCancellationRequested();
                    if (!string.IsNullOrWhiteSpace(page.Text))
                        sb.AppendLine(page.Text);
                }
            }
            catch { }

            string extracted = sb.ToString().Trim();
            if (!string.IsNullOrEmpty(extracted)) return extracted;

#if WINDOWS
            try
            {
                var file = await StorageFile.GetFileFromPathAsync(fullPath);
                var pdfDoc = await PdfDocument.LoadFromFileAsync(file);
                var engine = CreateWindowsOcrEngine(languageTag);
                var ocrSb = new StringBuilder();
                uint maxPages = Math.Min(pdfDoc.PageCount, 25u);
                for (uint i = 0; i < maxPages; i++)
                {
                    ct.ThrowIfCancellationRequested();
                    using var page = pdfDoc.GetPage(i);
                    using var memStream = new InMemoryRandomAccessStream();
                    await page.RenderToStreamAsync(memStream);
                    var decoder = await BitmapDecoder.CreateAsync(memStream);
                    var bitmap = await decoder.GetSoftwareBitmapAsync();
                    var res = await engine.RecognizeAsync(bitmap);
                    if (!string.IsNullOrWhiteSpace(res.Text)) ocrSb.AppendLine(res.Text);
                }
                return ocrSb.ToString();
            }
            catch
            {
                return "";
            }
#else
            return await Task.FromResult("");
#endif
        }

#if WINDOWS
        private static OcrEngine CreateWindowsOcrEngine(string? languageTag)
        {
            OcrEngine? engine = null;
            if (!string.IsNullOrEmpty(languageTag))
            {
                var targetLanguage = new Windows.Globalization.Language(languageTag);
                if (OcrEngine.IsLanguageSupported(targetLanguage))
                {
                    engine = OcrEngine.TryCreateFromLanguage(targetLanguage);
                }
            }
            engine ??= OcrEngine.TryCreateFromUserProfileLanguages();
            return engine ?? throw new InvalidOperationException("Could not create Windows OCR engine. Ensure a Windows Language Pack with OCR support is installed.");
        }
#endif

        private static async Task<(string Text, List<WordBox> Boxes)> RecognizeTextWithBoxesAsync(string fullPath, string? languageTag, CancellationToken ct)
        {
            var boxes = new List<WordBox>();
#if WINDOWS
            var storageFile = await StorageFile.GetFileFromPathAsync(fullPath);
            using var stream = await storageFile.OpenAsync(FileAccessMode.Read);
            var decoder = await BitmapDecoder.CreateAsync(stream);
            var bitmap = await decoder.GetSoftwareBitmapAsync();
            double pw = bitmap.PixelWidth > 0 ? bitmap.PixelWidth : 1;
            double ph = bitmap.PixelHeight > 0 ? bitmap.PixelHeight : 1;

            var engine = CreateWindowsOcrEngine(languageTag);
            var result = await engine.RecognizeAsync(bitmap);

            foreach (var line in result.Lines)
            {
                foreach (var word in line.Words)
                {
                    var r = word.BoundingRect;
                    boxes.Add(new WordBox(word.Text, r.X / pw, r.Y / ph, r.Width / pw, r.Height / ph));
                }
            }
            return (result.Text ?? "", boxes);
#else
            if (OperatingSystem.IsMacOS())
            {
                string? visionText = await TryMacOsVisionOcrAsync(fullPath, languageTag, ct);
                if (visionText != null) return (visionText, boxes);
            }

            var psi = new ProcessStartInfo
            {
                FileName = "tesseract",
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true
            };
            psi.ArgumentList.Add(fullPath);
            psi.ArgumentList.Add("stdout");
            psi.ArgumentList.Add("--psm");
            psi.ArgumentList.Add("3");
            if (!string.IsNullOrWhiteSpace(languageTag))
            {
                psi.ArgumentList.Add("-l");
                psi.ArgumentList.Add(languageTag);
            }

            using var proc = Process.Start(psi) ?? throw new InvalidOperationException("Failed to start tesseract. Install Tesseract OCR (`brew install tesseract` on macOS or `sudo apt install tesseract-ocr` on Linux).");
            string stdout = await proc.StandardOutput.ReadToEndAsync(ct);
            string stderr = await proc.StandardError.ReadToEndAsync(ct);
            await proc.WaitForExitAsync(ct);

            if (proc.ExitCode != 0 && !string.IsNullOrWhiteSpace(stderr) && stderr.Contains("Failed loading language", StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidOperationException($"Tesseract language pack '{languageTag}' is not installed.");
            }
            return (proc.ExitCode == 0 ? stdout : "", boxes);
#endif
        }

#if !WINDOWS
        private const string MacOsVisionSwift = @"
import Foundation
import Vision
import AppKit

guard let path = ProcessInfo.processInfo.environment[""IMGSEEK_IMAGE_PATH""],
      let nsImage = NSImage(contentsOfFile: path),
      let cgImage = nsImage.cgImage(forProposedRect: nil, context: nil, hints: nil) else {
    exit(0)
}
let request = VNRecognizeTextRequest()
request.recognitionLevel = .accurate
request.usesLanguageCorrection = true
if let lang = ProcessInfo.processInfo.environment[""IMGSEEK_OCR_LANG""], !lang.isEmpty {
    request.recognitionLanguages = [lang]
}
let handler = VNImageRequestHandler(cgImage: cgImage, options: [:])
try? handler.perform([request])
let lines = (request.results ?? []).compactMap { $0.topCandidates(1).first?.string }
print(lines.joined(separator: ""\n""))
";

        private static async Task<string?> TryMacOsVisionOcrAsync(string fullPath, string? languageTag, CancellationToken ct)
        {
            if (!File.Exists("/usr/bin/swift")) return null;
            try
            {
                var psi = new ProcessStartInfo
                {
                    FileName = "/usr/bin/swift",
                    RedirectStandardInput = true,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    UseShellExecute = false,
                    CreateNoWindow = true
                };
                psi.ArgumentList.Add("-");
                psi.Environment["IMGSEEK_IMAGE_PATH"] = fullPath;
                if (!string.IsNullOrWhiteSpace(languageTag))
                    psi.Environment["IMGSEEK_OCR_LANG"] = languageTag;

                using var proc = Process.Start(psi);
                if (proc == null) return null;
                await proc.StandardInput.WriteAsync(MacOsVisionSwift);
                proc.StandardInput.Close();
                string stdout = await proc.StandardOutput.ReadToEndAsync(ct);
                await proc.WaitForExitAsync(ct);
                return proc.ExitCode == 0 ? stdout : null;
            }
            catch
            {
                return null;
            }
        }
#endif

        public static string BuildHtml(Dictionary<string, List<string>> groups, string searchTerm, string copyBatName)
        {
            // reze ma queen 🥀
            var groupsJson = new StringBuilder("{");
            bool firstGroup = true;
            int totalCount = 0;
            foreach (var kvp in groups)
            {
                if (kvp.Value.Count == 0) continue;
                totalCount += kvp.Value.Count;

                if (!firstGroup) groupsJson.Append(',');
                firstGroup = false;

                groupsJson.Append('"').Append(EscJs(kvp.Key)).Append("\":{");

                var uris = new StringBuilder("[");
                var paths = new StringBuilder("[");
                for (int i = 0; i < kvp.Value.Count; i++)
                {
                    if (i > 0) { uris.Append(','); paths.Append(','); }
                    uris.Append('"').Append(new Uri(kvp.Value[i]).AbsoluteUri.Replace("\"", "\\\"")).Append('"');
                    paths.Append('"').Append(kvp.Value[i].Replace("\\", "\\\\").Replace("\"", "\\\"")).Append('"');
                }
                uris.Append(']');
                paths.Append(']');

                groupsJson.Append("\"uris\":").Append(uris).Append(",\"paths\":").Append(paths).Append("}");
            }
            groupsJson.Append('}');

            string th = EscHtml(searchTerm), bj = EscJs(copyBatName), cnt = totalCount.ToString();
            string mw = totalCount == 1 ? "" : "s", me = totalCount == 1 ? "" : "es";

            var h = new StringBuilder();
            h.AppendLine("<!DOCTYPE html><html lang=\"en\"><head><meta charset=\"UTF-8\">");
            h.AppendLine($"<title>ImgSeek \"{th}\"</title><style>");
            h.AppendLine("*{box-sizing:border-box;margin:0;padding:0}");
            h.AppendLine("body{font-family:'Segoe UI',sans-serif;background:#0d0d0d;color:#e0e0e0;min-height:100vh}");
            h.AppendLine(".header{background:linear-gradient(135deg,#1f132e,#1a1029,#2e144a);padding:28px 32px 20px;border-bottom:1px solid #ffffff18}");
            h.AppendLine(".header h1{font-size:1.7rem;font-weight:700;color:#fff}.header h1 span{color:#d8b4fe}");
            h.AppendLine(".header p{margin-top:6px;color:#c084fc;font-size:.95rem}");
            h.AppendLine(".toolbar{display:flex;gap:12px;flex-wrap:wrap;padding:16px 32px;background:#111827;border-bottom:1px solid #ffffff12;align-items:center}");
            h.AppendLine(".btn{display:inline-flex;align-items:center;gap:8px;padding:10px 20px;border:none;border-radius:8px;font-size:.9rem;font-weight:600;cursor:pointer;transition:all .2s}");
            h.AppendLine(".btn-copy{background:linear-gradient(135deg,#a855f7,#8b5cf6);color:#fff}.btn-copy:hover{background:linear-gradient(135deg,#c084fc,#a855f7);transform:translateY(-1px)}");
            h.AppendLine(".btn-dl{background:linear-gradient(135deg,#10b981,#059669);color:#fff}.btn-dl:hover{background:linear-gradient(135deg,#34d399,#10b981);transform:translateY(-1px)}");
            h.AppendLine(".btn-paths{background:#211a2d;color:#d8b4fe;border:1px solid #8b5cf640}.btn-paths:hover{background:#2e2240;transform:translateY(-1px)}");
            h.AppendLine(".badge{margin-left:auto;background:#2e144a;padding:6px 14px;border-radius:20px;font-size:.85rem;color:#d8b4fe;font-weight:600;border:1px solid #d8b4fe40}");
            h.AppendLine(".toast{position:fixed;bottom:28px;left:50%;transform:translateX(-50%) translateY(80px);background:#8b5cf6;color:#fff;padding:12px 24px;border-radius:10px;font-weight:600;transition:transform .3s cubic-bezier(.34,1.56,.64,1);z-index:9999;pointer-events:none;box-shadow:0 4px 20px #0005}");
            h.AppendLine(".toast.show{transform:translateX(-50%) translateY(0)}");
            h.AppendLine(".panel{display:none;background:#111827;padding:16px 32px;border-bottom:1px solid #ffffff12}.panel.open{display:block}");
            h.AppendLine(".panel textarea{width:100%;height:130px;background:#0d1117;color:#c9d1d9;border:1px solid #30363d;border-radius:8px;padding:10px;font-family:monospace;font-size:.82rem;resize:vertical}");
            h.AppendLine(".section{margin-bottom:28px;background:#11162240;border-bottom:1px solid #ffffff06;padding-bottom:12px}");
            h.AppendLine(".section-header{font-size:1.2rem;font-weight:600;color:#94a3b8;padding:16px 32px 8px;border-bottom:1px solid #ffffff0a}");
            h.AppendLine(".section-header span{color:#a855f7}");
            h.AppendLine(".section-header .section-count{color:#475569;font-size:0.95rem;font-weight:normal;margin-left:8px}");
            h.AppendLine(".grid{display:grid;grid-template-columns:repeat(auto-fill,minmax(200px,1fr));gap:14px;padding:16px 32px}");
            h.AppendLine(".card{background:#161b22;border-radius:10px;overflow:hidden;border:1px solid #ffffff0f;transition:transform .2s,box-shadow .2s,border-color .2s}");
            h.AppendLine(".card:hover{transform:translateY(-4px);box-shadow:0 8px 30px #0008;border-color:#8b5cf640}");
            h.AppendLine(".card img{width:100%;height:170px;object-fit:cover;display:block;cursor:pointer}");
            h.AppendLine(".card-foot{padding:8px 10px;display:flex;align-items:center;gap:6px}");
            h.AppendLine(".card-name{font-size:.75rem;color:#8b949e;white-space:nowrap;overflow:hidden;text-overflow:ellipsis;flex:1}");
            h.AppendLine(".cp-btn{background:#211a2d;border:1px solid #8b5cf640;color:#d8b4fe;border-radius:5px;padding:3px 8px;font-size:.7rem;font-weight:600;cursor:pointer;flex-shrink:0}");
            h.AppendLine(".cp-btn:hover{background:#2e2240}");
            h.AppendLine(".lb{display:none;position:fixed;inset:0;background:rgba(0,0,0,.9);justify-content:center;align-items:center;z-index:1000;backdrop-filter:blur(4px)}.lb.on{display:flex}");
            h.AppendLine(".lb img{max-width:92vw;max-height:88vh;border-radius:10px;box-shadow:0 0 60px #000a;object-fit:contain}");
            h.AppendLine(".lb-x{position:fixed;top:18px;right:26px;font-size:34px;color:#fff;cursor:pointer;opacity:.7}.lb-x:hover{opacity:1}");
            h.AppendLine(".lb-p{position:fixed;bottom:20px;left:50%;transform:translateX(-50%);background:#161b22cc;backdrop-filter:blur(6px);padding:8px 18px;border-radius:8px;font-size:.8rem;color:#c084fc;max-width:90vw;white-space:nowrap;overflow:hidden;text-overflow:ellipsis}");
            h.AppendLine("</style></head><body>");
            h.AppendLine($"<div class=\"header\"><h1>ImgSeek &mdash; <span>&quot;{th}&quot;</span></h1><p>Found {cnt} matching file{mw} using offline OCR</p></div>");
            h.AppendLine($"<div class=\"toolbar\"><button class=\"btn btn-copy\" onclick=\"copyAll()\">&#128190; Copy All Photos</button><button class=\"btn btn-dl\" onclick=\"downloadAll()\">&#128229; Download All</button><button class=\"btn btn-paths\" id=\"btnP\" onclick=\"togglePaths()\">&#128196; Show File Paths</button><span class=\"badge\">{cnt} match{me}</span></div>");
            h.AppendLine("<div class=\"panel\" id=\"panel\"><textarea id=\"ptxt\" readonly></textarea></div>");
            h.AppendLine("<div id=\"sections\"></div>");
            h.AppendLine("<div class=\"lb\" id=\"lb\" onclick=\"closeLb(event)\"><span class=\"lb-x\" onclick=\"closeLb()\">&#10005;</span><img id=\"lbImg\" src=\"\" alt=\"\"><div class=\"lb-p\" id=\"lbP\"></div></div>");
            h.AppendLine("<div class=\"toast\" id=\"toast\"></div>");
            // reze ma queen 🥀
            h.AppendLine("<script>");
            h.AppendLine("function escHtml(s){return s.replace(/&/g,'&amp;').replace(/</g,'&lt;').replace(/>/g,'&gt;').replace(/\"/g,'&quot;');}");
            h.AppendLine($"var GROUPS={groupsJson};var BAT='{bj}';");
            h.AppendLine("var container=document.getElementById('sections');");
            h.AppendLine("var globalIndex=0; var allUris=[]; var allPaths=[];");
            h.AppendLine("for(var groupName in GROUPS){");
            h.AppendLine("  if(!GROUPS.hasOwnProperty(groupName)) continue;");
            h.AppendLine("  var group = GROUPS[groupName];");
            h.AppendLine("  if(group.uris.length === 0) continue;");
            h.AppendLine("  var sec = document.createElement('div'); sec.className='section';");
            h.AppendLine("  var header = document.createElement('h2'); header.className='section-header';");
            h.AppendLine("  header.innerHTML = 'Keyword: <span>' + escHtml(groupName) + '</span> <span class=\"section-count\">(' + group.uris.length + ' match' + (group.uris.length===1?'':'es') + ')</span>';");
            h.AppendLine("  sec.appendChild(header);");
            h.AppendLine("  var grid = document.createElement('div'); grid.className='grid';");
            h.AppendLine("  group.uris.forEach(function(uri,i){");
            h.AppendLine("    var path = group.paths[i];");
            h.AppendLine("    var f = path.split(/[\\\\/]/).pop();");
            h.AppendLine("    var localIndex = globalIndex++;");
            h.AppendLine("    allUris.push(uri); allPaths.push(path);");
            h.AppendLine("    var c = document.createElement('div'); c.className='card';");
            h.AppendLine("    var im = document.createElement('img'); im.src=uri; im.alt=f; im.loading='lazy';");
            h.AppendLine("    im.onclick = (function(idx){ return function(){ openLb(idx); }; })(localIndex);");
            h.AppendLine("    var ft = document.createElement('div'); ft.className='card-foot';");
            h.AppendLine("    var nm = document.createElement('span'); nm.className='card-name'; nm.title=path; nm.textContent=f;");
            h.AppendLine("    var cb = document.createElement('button'); cb.className='cp-btn'; cb.textContent='Copy path';");
            h.AppendLine("    cb.onclick = (function(p){ return function(e){ e.stopPropagation(); navigator.clipboard.writeText(p).then(function(){ toast('Path copied!'); }); }; })(path);");
            h.AppendLine("    ft.appendChild(nm); ft.appendChild(cb); c.appendChild(im); c.appendChild(ft); grid.appendChild(c);");
            h.AppendLine("  });");
            h.AppendLine("  sec.appendChild(grid); container.appendChild(sec);");
            h.AppendLine("}");
            h.AppendLine("function openLb(i){document.getElementById('lbImg').src=allUris[i];document.getElementById('lbP').textContent=allPaths[i];document.getElementById('lb').classList.add('on');}");
            h.AppendLine("function closeLb(e){if(!e||e.target===document.getElementById('lb')||e.target.classList.contains('lb-x')){document.getElementById('lb').classList.remove('on');document.getElementById('lbImg').src='';}}");
            h.AppendLine("document.addEventListener('keydown',function(e){if(e.key==='Escape')closeLb();});");
            h.AppendLine("function togglePaths(){var p=document.getElementById('panel'),b=document.getElementById('btnP');if(p.classList.toggle('open')){document.getElementById('ptxt').value=allPaths.join('\\r\\n');b.textContent='Hide File Paths';}else{b.textContent='Show File Paths';}}");
            h.AppendLine("function copyAll(){var base=location.href.replace(/\\?.*/,'');var dir=base.substring(0,base.lastIndexOf('/')+1);var a=document.createElement('a');a.href=dir+BAT.replace(/ /g,'%20');a.click();toast('Opening copy tool...');}");
            h.AppendLine("function downloadAll(){if(allUris.length===0)return;allUris.forEach(function(uri,i){setTimeout(function(){var f=allPaths[i].split(/[\\\\/]/).pop();var a=document.createElement('a');a.href=uri;a.download=f;document.body.appendChild(a);a.click();document.body.removeChild(a);},i*150);});toast('Downloading '+allUris.length+' photo(s)...');}");
            h.AppendLine("var tt;function toast(m){var t=document.getElementById('toast');t.textContent=m;t.classList.add('show');clearTimeout(tt);tt=setTimeout(function(){t.classList.remove('show');},2500);}");
            h.AppendLine("</script></body></html>");
            return h.ToString();
        }

        public static string BuildCopyBat(List<string> matches, string searchTerm)
        {
            var sb = new StringBuilder();
            sb.AppendLine("@echo off\nchcp 65001 >nul\ntitle ImgSeek - Copy matched photos");
            string safeSearchTerm = searchTerm.Replace("\"", "").Replace("%", "%%").Replace("&", "^&");
            sb.AppendLine($"echo Found {matches.Count} photo(s) matching \"{safeSearchTerm}\".\necho.");
            sb.AppendLine("set /p \"DEST=Enter destination folder to copy photos into: \"\necho.");
            sb.AppendLine("if not exist \"%DEST%\" (mkdir \"%DEST%\"\necho Created folder: %DEST%\n)");
            sb.AppendLine($"echo Copying {matches.Count} file(s)...\necho.");
            foreach (var p in matches)
            {
                string safePath = p.Replace("\"", "").Replace("%", "%%");
                sb.AppendLine($"copy /Y \"{safePath}\" \"%DEST%\\\"");
            }
            sb.AppendLine($"echo.\necho Done! {matches.Count} file(s) copied to \"%DEST%\"\necho.\npause");
            return sb.ToString();
        }

        // reze ma queen 🥀
        public static string SanitizeFileName(string name) =>
            string.Concat(name.Split(Path.GetInvalidFileNameChars())).Trim();

        private static string EscHtml(string s) =>
            s.Replace("&", "&amp;").Replace("<", "&lt;").Replace(">", "&gt;").Replace("\"", "&quot;");

        private static string EscJs(string s) =>
            s.Replace("\\", "\\\\").Replace("'", "\\'").Replace("\"", "\\\"");
    }
}
