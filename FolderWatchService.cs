using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

namespace ImgSeek
{
    /// <summary>
    /// Debounced FileSystemWatcher that auto-indexes new or modified images/PDFs in the background.
    /// </summary>
    public sealed class FolderWatchService : IDisposable
    {
        private readonly List<FileSystemWatcher> _watchers = new();
        private readonly ConcurrentQueue<string> _pending = new();
        private readonly CancellationTokenSource _cts = new();
        private readonly Timer _debounceTimer;
        private int _processing;

        public event Action<string>? FileIndexed;

        public FolderWatchService()
        {
            _debounceTimer = new Timer(_ => _ = FlushQueueAsync(), null, Timeout.Infinite, Timeout.Infinite);
        }

        public void WatchFolders(string folderInput)
        {
            ClearWatchers();
            var dirs = folderInput.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            foreach (var dir in dirs)
            {
                if (!Directory.Exists(dir)) continue;
                try
                {
                    var fsw = new FileSystemWatcher(dir)
                    {
                        IncludeSubdirectories = true,
                        InternalBufferSize = 65536,
                        NotifyFilter = NotifyFilters.FileName | NotifyFilters.LastWrite | NotifyFilters.Size,
                        EnableRaisingEvents = true
                    };
                    fsw.Created += OnFsEvent;
                    fsw.Changed += OnFsEvent;
                    fsw.Renamed += (_, e) => EnqueueIfSupported(e.FullPath);
                    _watchers.Add(fsw);
                }
                catch { }
            }
        }

        private void OnFsEvent(object sender, FileSystemEventArgs e) => EnqueueIfSupported(e.FullPath);

        private void EnqueueIfSupported(string path)
        {
            if (!OcrScannerCore.SupportedExtensions.Contains(Path.GetExtension(path))) return;
            _pending.Enqueue(path);
            _debounceTimer.Change(600, Timeout.Infinite);
        }

        private async Task FlushQueueAsync()
        {
            if (Interlocked.Exchange(ref _processing, 1) == 1) return;
            try
            {
                var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                while (_pending.TryDequeue(out string? path))
                {
                    if (_cts.IsCancellationRequested) break;
                    if (!seen.Add(path)) continue;
                    try
                    {
                        await OcrScannerCore.IndexSingleFileAsync(path, null, _cts.Token);
                        FileIndexed?.Invoke(path);
                    }
                    catch { }
                }
            }
            finally
            {
                Interlocked.Exchange(ref _processing, 0);
            }
        }

        private void ClearWatchers()
        {
            foreach (var w in _watchers)
            {
                try { w.Dispose(); }
                catch { }
            }
            _watchers.Clear();
        }

        public void Dispose()
        {
            _cts.Cancel();
            _debounceTimer.Dispose();
            ClearWatchers();
            _cts.Dispose();
        }
    }
}
