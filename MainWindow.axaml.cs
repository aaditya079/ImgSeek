// reze ma queen 🥀
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using Path = System.IO.Path;

namespace ImgSeek
{
    public partial class MainWindow : Window
    {
        private const int SectionPageSize = 60;
        private readonly List<ScanMatch> _matches = new();
        private Dictionary<string, List<ScanMatch>> _rawDetailedResults = new();
        private Dictionary<string, List<string>> _lastResults = new();
        private CancellationTokenSource? _cts;
        private string _activeFolder = "";
        private string _activeTerm = "";
        private int _previewIndex = -1;
        private List<WordBox> _currentPreviewBoxes = new();
        private readonly DispatcherTimer _msgTimer = new() { Interval = TimeSpan.FromSeconds(3.5) };
        private readonly DispatcherTimer _instantTimer = new() { Interval = TimeSpan.FromMilliseconds(180) };
        private readonly SemaphoreSlim _thumbGate = new(4);
        private readonly FolderWatchService _watcher = new();
        private bool _isScanning;

        public MainWindow()
        {
            // reze ma queen 🥀
            InitializeComponent();

            try
            {
                using var iconStream = AssetLoader.Open(new Uri("avares://ImgSeek/imgseek_icon.png"));
                Icon = new WindowIcon(iconStream);
            }
            catch { }

            WireClearButton(FolderBox, ClearFolderBtn);
            WireClearButton(SearchBox, ClearSearchBtn);

            _msgTimer.Tick += (_, _) =>
            {
                _msgTimer.Stop();
                HideMsg();
            };

            _instantTimer.Tick += (_, _) =>
            {
                _instantTimer.Stop();
                RunInstantCachedSearch();
            };

            SearchBox.TextChanged += (_, _) =>
            {
                if (!_isScanning && !string.IsNullOrWhiteSpace(FolderBox.Text) && !string.IsNullOrWhiteSpace(SearchBox.Text))
                {
                    _instantTimer.Stop();
                    _instantTimer.Start();
                }
            };

            _watcher.FileIndexed += _ => Dispatcher.UIThread.Post(() =>
            {
                if (!string.IsNullOrWhiteSpace(SearchBox.Text) && !_isScanning)
                    RunInstantCachedSearch();
            });

            Closed += (_, _) => _watcher.Dispose();

            AddHandler(DragDrop.DragEnterEvent, MainWindow_DragEnter);
            AddHandler(DragDrop.DragOverEvent, MainWindow_DragOver);
            AddHandler(DragDrop.DragLeaveEvent, MainWindow_DragLeave);
            AddHandler(DragDrop.DropEvent, MainWindow_Drop);
            AddHandler(KeyDownEvent, Window_KeyDown, RoutingStrategies.Tunnel);

            RefreshRecentFolders();
        }

        private void RefreshRecentFolders()
        {
            RecentFoldersPanel.Children.Clear();
            List<string> recents;
            try { recents = OcrCacheStore.Instance.GetRecentFolders(5); }
            catch { recents = new List<string>(); }

            if (recents.Count == 0)
            {
                RecentFoldersRow.IsVisible = false;
                return;
            }

            foreach (var folder in recents)
            {
                string label = Path.GetFileName(folder.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
                if (string.IsNullOrEmpty(label)) label = folder;

                var chip = new Button
                {
                    Content = label,
                    FontSize = 11.5,
                    Padding = new Thickness(10, 4),
                    CornerRadius = new CornerRadius(6),
                    Background = new SolidColorBrush(Color.Parse("#111827")),
                    Foreground = new SolidColorBrush(Color.Parse("#CBD5E1")),
                    BorderBrush = new SolidColorBrush(Color.Parse("#24FFFFFF")),
                    BorderThickness = new Thickness(1),
                    Cursor = new Cursor(StandardCursorType.Hand)
                };
                ToolTip.SetTip(chip, folder);
                chip.Click += (_, _) =>
                {
                    FolderBox.Text = folder;
                    UpdateWatcher();
                };
                RecentFoldersPanel.Children.Add(chip);
            }
            RecentFoldersRow.IsVisible = true;
        }

        private static void WireClearButton(TextBox tb, Button clearBtn)
        {
            void Refresh() => clearBtn.IsVisible = !string.IsNullOrEmpty(tb.Text);
            tb.TextChanged += (_, _) => Refresh();
            Refresh();
        }

        private void ClearFolder_Click(object? sender, RoutedEventArgs e)
        {
            FolderBox.Text = "";
            FolderBox.Focus();
            UpdateWatcher();
        }

        private void ClearSearch_Click(object? sender, RoutedEventArgs e)
        {
            SearchBox.Text = "";
            SearchBox.Focus();
        }

        private string GetInput(TextBox tb) => (tb.Text ?? "").Trim();

        private void UpdateWatcher()
        {
            if (AutoWatchCheck.IsChecked == true && !string.IsNullOrWhiteSpace(FolderBox.Text))
                _watcher.WatchFolders(FolderBox.Text);
            else
                _watcher.WatchFolders("");
        }

        private void AutoWatch_Changed(object? sender, RoutedEventArgs e) => UpdateWatcher();

        private async void Window_KeyDown(object? sender, KeyEventArgs e)
        {
            if (IndexModalOverlay.IsVisible && e.Key == Key.Escape)
            {
                IndexModalOverlay.IsVisible = false;
                e.Handled = true;
                return;
            }

            if (PreviewOverlay.IsVisible)
            {
                if (e.Key == Key.Escape) { ClosePreview(); e.Handled = true; return; }
                if (e.Key == Key.Left) { NavigatePreview(-1); e.Handled = true; return; }
                if (e.Key == Key.Right) { NavigatePreview(1); e.Handled = true; return; }
            }

            bool isCmd = e.KeyModifiers.HasFlag(KeyModifiers.Control) || e.KeyModifiers.HasFlag(KeyModifiers.Meta);
            if (isCmd)
            {
                if (e.Key == Key.F) { SearchBox.Focus(); SearchBox.SelectAll(); e.Handled = true; return; }
                if (e.Key == Key.O && ScanBtn.IsEnabled) { await BrowseFoldersAsync(); e.Handled = true; return; }
            }

            if (e.Key == Key.Escape)
            {
                if (_cts != null && CancelBtn.IsEnabled)
                {
                    Cancel_Click(this, new RoutedEventArgs());
                    e.Handled = true;
                }
                else if (MsgBar.IsVisible)
                {
                    HideMsg();
                    e.Handled = true;
                }
            }
        }

        private async void Browse_Click(object? sender, RoutedEventArgs e) => await BrowseFoldersAsync();

        private async Task BrowseFoldersAsync()
        {
            var folders = await StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions
            {
                Title = "Select folder(s) to scan",
                AllowMultiple = true
            });

            if (folders.Count == 0) return;

            var paths = new List<string>();
            foreach (var f in folders)
            {
                string? local = f.TryGetLocalPath();
                if (!string.IsNullOrEmpty(local)) paths.Add(local);
            }

            if (paths.Count > 0)
            {
                string joined = string.Join(";", paths);
                FolderBox.Text = string.IsNullOrWhiteSpace(FolderBox.Text)
                    ? joined
                    : FolderBox.Text.TrimEnd(';') + ";" + joined;
                UpdateWatcher();
            }
        }

        private void RunInstantCachedSearch()
        {
            string folder = GetInput(FolderBox);
            string term = GetInput(SearchBox);
            if (string.IsNullOrWhiteSpace(folder) || string.IsNullOrWhiteSpace(term)) return;

            var options = new ScanOptions
            {
                CaseSensitive = CaseSensitiveCheck.IsChecked == true,
                UseRegex = RegexCheck.IsChecked == true,
                MatchAllKeywords = MatchAllCheck.IsChecked == true
            };
            if (options.UseRegex) return;

            var cached = OcrScannerCore.SearchCachedInstant(folder, term, options);
            if (cached.Count == 0) return;

            _activeFolder = folder;
            _activeTerm = term;
            _rawDetailedResults = cached;
            ApplyFiltersAndRenderResults(fromCacheOnly: true);
        }

        private async void Scan_Click(object? sender, RoutedEventArgs e) => await RunScanAsync();

        private async void SearchBox_KeyDown(object? sender, KeyEventArgs e)
        {
            if (e.Key == Key.Enter)
            {
                e.Handled = true;
                _instantTimer.Stop();
                await RunScanAsync();
            }
        }

        private async Task RunScanAsync()
        {
            // reze ma queen 🥀
            _instantTimer.Stop();
            string folder = GetInput(FolderBox);
            string term = GetInput(SearchBox);

            var folders = folder.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            if (folders.Length == 0) { ShowMsg("Please enter or drop a folder path to scan.", error: true); FolderBox.Focus(); return; }
            foreach (var f in folders)
            {
                if (!Directory.Exists(f)) { ShowMsg($"Folder not found: {f}", error: true); FolderBox.Focus(); return; }
            }
            if (string.IsNullOrWhiteSpace(term)) { ShowMsg("Please enter a search keyword.", error: true); SearchBox.Focus(); return; }

            HideMsg();
            _matches.Clear();
            _rawDetailedResults.Clear();
            _lastResults.Clear();
            ResultsStack.Children.Clear();
            _activeFolder = folder;
            _activeTerm = term;

            EmptyState.IsVisible = false;
            ResultsScroll.IsVisible = true;
            FooterBar.IsVisible = false;
            ProgressPanel.IsVisible = true;
            SetControls(scanning: true);

            ScanProgressBar.Value = 0;
            ProgressPct.Text = "0%";
            ProgressStats.Text = "Reading directory…";
            ProgressFile.Text = "";
            MatchStats.Text = "";

            _cts = new CancellationTokenSource();
            var token = _cts.Token;

            var progress = new Progress<ScanProgress>(p => Dispatcher.UIThread.Post(() =>
            {
                if (token.IsCancellationRequested) return;
                ProgressFile.Text = p.CurrentFile;
                if (p.Total > 0)
                {
                    double pct = (double)p.Current / p.Total * 100;
                    if (pct > ScanProgressBar.Value)
                    {
                        ScanProgressBar.Value = pct;
                        ProgressPct.Text = $"{Math.Round(pct)}%";
                    }
                    ProgressStats.Text = $"Scanned {p.Current} / {p.Total}";
                }
                if (p.IsMatch && p.MatchPath != null)
                {
                    if (!_matches.Exists(m => m.FilePath == p.MatchPath))
                        _matches.Add(new ScanMatch(p.MatchPath, "", new List<WordBox>()));
                    MatchStats.Text = $"{_matches.Count} match{(_matches.Count == 1 ? "" : "es")}";
                }
            }));

            try
            {
                try
                {
                    OcrCacheStore.Instance.RecordRecentFolder(folder);
                    RefreshRecentFolders();
                }
                catch { }

                UpdateWatcher();

                var options = new ScanOptions
                {
                    CaseSensitive = CaseSensitiveCheck.IsChecked == true,
                    UseRegex = RegexCheck.IsChecked == true,
                    LanguageTag = null,
                    MatchAllKeywords = MatchAllCheck.IsChecked == true
                };
                _rawDetailedResults = await Task.Run(() => OcrScannerCore.RunScanWithSnippetsAsync(folder, term, options, progress, token), token);

                ScanProgressBar.Value = 100;
                ProgressPct.Text = "100%";
                ProgressFile.Text = "Scan complete";
                ProgressStats.Text = $"Finished — {folder}";

                ApplyFiltersAndRenderResults(fromCacheOnly: false);
            }
            catch (OperationCanceledException)
            {
                ProgressFile.Text = "Cancelled by user.";
                ShowMsg("Scan cancelled.", error: false);
                if (_matches.Count > 0) FooterBar.IsVisible = true;
                else
                {
                    EmptyTitle.Text = "Scan cancelled";
                    EmptyMsg.Text = "Adjust your keywords or folder and run Scan again.";
                    EmptyState.IsVisible = true;
                    ResultsScroll.IsVisible = false;
                }
            }
            catch (Exception ex)
            {
                ShowMsg($"Error: {ex.Message}", error: true);
                EmptyTitle.Text = "Scan failed";
                EmptyMsg.Text = "Check the folder path, permissions, or OCR backend, then try again.";
                EmptyState.IsVisible = true;
                ResultsScroll.IsVisible = false;
            }
            finally
            {
                SetControls(scanning: false);
                _cts?.Dispose();
                _cts = null;
            }
        }

        private void FilterOrSort_Changed(object? sender, SelectionChangedEventArgs e)
        {
            if (_rawDetailedResults.Count > 0 && !_isScanning)
                ApplyFiltersAndRenderResults(fromCacheOnly: false);
        }

        private void ApplyFiltersAndRenderResults(bool fromCacheOnly)
        {
            if (ResultsStack == null) return;
            int typeFilter = TypeFilterBox?.SelectedIndex ?? 0;   // 0=All, 1=Images, 2=PDFs
            int dateFilter = DateFilterBox?.SelectedIndex ?? 0;   // 0=Any, 1=7d, 2=30d
            int sortMode = SortBox?.SelectedIndex ?? 0;           // 0=Relevance, 1=Newest, 2=Name

            long minTicks = 0;
            if (dateFilter == 1) minTicks = DateTime.UtcNow.AddDays(-7).Ticks;
            else if (dateFilter == 2) minTicks = DateTime.UtcNow.AddDays(-30).Ticks;

            var filtered = new Dictionary<string, List<ScanMatch>>(StringComparer.OrdinalIgnoreCase);
            _lastResults = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);

            int totalMatches = 0;
            foreach (var kvp in _rawDetailedResults)
            {
                var list = new List<ScanMatch>();
                foreach (var m in kvp.Value)
                {
                    bool isPdf = Path.GetExtension(m.FilePath).Equals(".pdf", StringComparison.OrdinalIgnoreCase);
                    if (typeFilter == 1 && isPdf) continue;
                    if (typeFilter == 2 && !isPdf) continue;
                    if (minTicks > 0 && m.MtimeTicks > 0 && m.MtimeTicks < minTicks) continue;
                    list.Add(m);
                }

                if (sortMode == 1) list.Sort((a, b) => b.MtimeTicks.CompareTo(a.MtimeTicks));
                else if (sortMode == 2) list.Sort((a, b) => string.Compare(Path.GetFileName(a.FilePath), Path.GetFileName(b.FilePath), StringComparison.OrdinalIgnoreCase));
                else list.Sort((a, b) => a.Rank.CompareTo(b.Rank));

                filtered[kvp.Key] = list;
                var paths = new List<string>(list.Count);
                foreach (var item in list) paths.Add(item.FilePath);
                _lastResults[kvp.Key] = paths;
                totalMatches += list.Count;
            }

            ResultsStack.Children.Clear();
            _matches.Clear();

            if (totalMatches == 0)
            {
                if (!fromCacheOnly) ShowMsg($"No matches found for \"{_activeTerm}\" with current filters.", error: false);
                EmptyTitle.Text = $"No matches for \"{_activeTerm}\"";
                EmptyMsg.Text = "Try changing your keyword, clearing filters, or running a full Scan.";
                EmptyState.IsVisible = true;
                ResultsScroll.IsVisible = false;
                FooterBar.IsVisible = false;
                return;
            }

            EmptyState.IsVisible = false;
            ResultsScroll.IsVisible = true;
            FooterBar.IsVisible = true;
            FooterCount.Text = fromCacheOnly
                ? $"{totalMatches} cached match{(totalMatches == 1 ? "" : "es")}"
                : $"{totalMatches} match{(totalMatches == 1 ? "" : "es")}";

            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var kvp in filtered)
            {
                foreach (var m in kvp.Value)
                {
                    if (seen.Add(m.FilePath)) _matches.Add(m);
                }
            }

            foreach (var kvp in filtered)
            {
                if (kvp.Value.Count == 0) continue;

                var sectionPanel = new StackPanel { Margin = new Thickness(0, 0, 0, 24) };
                var headerGrid = new Grid
                {
                    Margin = new Thickness(8, 0, 8, 10),
                    ColumnDefinitions = new ColumnDefinitions("*,Auto")
                };

                var headerText = new TextBlock
                {
                    Text = $"Keyword: {kvp.Key}",
                    Foreground = new SolidColorBrush(Color.Parse("#C084FC")),
                    FontSize = 14,
                    FontWeight = FontWeight.SemiBold,
                    VerticalAlignment = VerticalAlignment.Center
                };

                var countText = new TextBlock
                {
                    Text = $"{kvp.Value.Count} match{(kvp.Value.Count == 1 ? "" : "es")}",
                    Foreground = new SolidColorBrush(Color.Parse("#94A3B8")),
                    FontSize = 12,
                    FontWeight = FontWeight.SemiBold,
                    VerticalAlignment = VerticalAlignment.Center
                };

                Grid.SetColumn(headerText, 0);
                Grid.SetColumn(countText, 1);
                headerGrid.Children.Add(headerText);
                headerGrid.Children.Add(countText);
                sectionPanel.Children.Add(headerGrid);

                var wrap = new WrapPanel { Orientation = Orientation.Horizontal };
                var sectionItems = kvp.Value;
                int rendered = 0;

                void RenderNextPage(Button? loadMoreBtn)
                {
                    int end = Math.Min(rendered + SectionPageSize, sectionItems.Count);
                    for (int i = rendered; i < end; i++)
                    {
                        AddImageCardToWrap(sectionItems[i], wrap);
                    }
                    rendered = end;
                    if (loadMoreBtn != null)
                    {
                        int remaining = sectionItems.Count - rendered;
                        if (remaining > 0)
                            loadMoreBtn.Content = $"Load {Math.Min(SectionPageSize, remaining)} more ({remaining} remaining)";
                        else
                            sectionPanel.Children.Remove(loadMoreBtn);
                    }
                }

                RenderNextPage(null);
                sectionPanel.Children.Add(wrap);

                if (rendered < sectionItems.Count)
                {
                    int remaining = sectionItems.Count - rendered;
                    var loadMoreBtn = new Button
                    {
                        Content = $"Load {Math.Min(SectionPageSize, remaining)} more ({remaining} remaining)",
                        Margin = new Thickness(8, 10, 8, 0),
                        Padding = new Thickness(16, 8),
                        CornerRadius = new CornerRadius(8),
                        Background = new SolidColorBrush(Color.Parse("#111827")),
                        Foreground = new SolidColorBrush(Color.Parse("#E2E8F0")),
                        BorderBrush = new SolidColorBrush(Color.Parse("#24FFFFFF")),
                        BorderThickness = new Thickness(1),
                        Cursor = new Cursor(StandardCursorType.Hand)
                    };
                    loadMoreBtn.Click += (_, _) => RenderNextPage(loadMoreBtn);
                    sectionPanel.Children.Add(loadMoreBtn);
                }

                ResultsStack.Children.Add(sectionPanel);
            }
        }

        private void SetControls(bool scanning)
        {
            _isScanning = scanning;
            ScanBtn.IsEnabled = !scanning;
            CancelBtn.IsEnabled = scanning;
            FolderBox.IsEnabled = !scanning;
            SearchBox.IsEnabled = !scanning;
        }

        private void Cancel_Click(object? sender, RoutedEventArgs e)
        {
            _cts?.Cancel();
            CancelBtn.IsEnabled = false;
            ProgressFile.Text = "Cancelling…";
        }

        private void AddImageCardToWrap(ScanMatch match, WrapPanel parentPanel)
        {
            string path = match.FilePath;
            string snippet = match.Snippet;
            bool isPdf = Path.GetExtension(path).Equals(".pdf", StringComparison.OrdinalIgnoreCase);

            var normalBorder = new SolidColorBrush(Color.Parse("#1AFFFFFF"));
            var hoverBorder = new SolidColorBrush(Color.Parse("#8B5CF6"));
            var focusBorder = new SolidColorBrush(Color.Parse("#C084FC"));

            var card = new Border
            {
                Width = 224,
                Margin = new Thickness(7),
                CornerRadius = new CornerRadius(12),
                Background = new SolidColorBrush(Color.Parse("#0F172A")),
                BorderBrush = normalBorder,
                BorderThickness = new Thickness(1),
                Cursor = new Cursor(StandardCursorType.Hand),
                ClipToBounds = true,
                Focusable = true
            };
            AutomationProperties.SetName(card, $"Preview {Path.GetFileName(path)}");

            var sp = new StackPanel();

            var img = new Image { Height = 152, Stretch = Stretch.UniformToFill };
            if (!isPdf) _ = LoadThumbnailAsync(img, path);

            var overlay = new Border
            {
                Background = new SolidColorBrush(Color.Parse("#99070B14")),
                Opacity = 0,
                IsHitTestVisible = false,
                Child = new Border
                {
                    Background = new SolidColorBrush(Color.Parse("#8B5CF6")),
                    CornerRadius = new CornerRadius(6),
                    Padding = new Thickness(10, 5),
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center,
                    Child = new TextBlock
                    {
                        Text = isPdf ? "Open PDF" : "Quick Preview",
                        Foreground = Brushes.White,
                        FontSize = 11.5,
                        FontWeight = FontWeight.SemiBold
                    }
                }
            };

            var imgGrid = new Grid { Height = 152, Background = new SolidColorBrush(Color.Parse("#070B14")) };
            if (isPdf)
            {
                imgGrid.Children.Add(new TextBlock
                {
                    Text = "PDF Document",
                    Foreground = new SolidColorBrush(Color.Parse("#94A3B8")),
                    FontSize = 13,
                    FontWeight = FontWeight.SemiBold,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center
                });
            }
            else
            {
                imgGrid.Children.Add(img);
            }
            imgGrid.Children.Add(overlay);
            sp.Children.Add(imgGrid);

            card.PointerEntered += (_, _) =>
            {
                if (!card.IsFocused) card.BorderBrush = hoverBorder;
                overlay.Opacity = 1;
            };
            card.PointerExited += (_, _) =>
            {
                card.BorderBrush = card.IsFocused ? focusBorder : normalBorder;
                overlay.Opacity = 0;
            };
            card.GotFocus += (_, _) =>
            {
                card.BorderBrush = focusBorder;
                card.BorderThickness = new Thickness(2);
            };
            card.LostFocus += (_, _) =>
            {
                card.BorderBrush = normalBorder;
                card.BorderThickness = new Thickness(1);
            };
            card.PointerReleased += (_, e) =>
            {
                if (e.InitialPressMouseButton == MouseButton.Left)
                {
                    if (isPdf) OpenFile(path);
                    else OpenPreview(match);
                }
            };
            card.KeyDown += (_, e) =>
            {
                if (e.Key == Key.Enter || e.Key == Key.Space)
                {
                    if (isPdf) OpenFile(path);
                    else OpenPreview(match);
                    e.Handled = true;
                }
            };

            var footStack = new StackPanel { Margin = new Thickness(10, 8, 10, 10), Spacing = 5 };
            var foot = new DockPanel();

            var copyBtn = new Button
            {
                Content = "Copy",
                FontSize = 11,
                FontWeight = FontWeight.SemiBold,
                Padding = new Thickness(10, 4),
                CornerRadius = new CornerRadius(6),
                Background = new SolidColorBrush(Color.Parse("#1E293B")),
                Foreground = new SolidColorBrush(Color.Parse("#E2E8F0")),
                BorderThickness = new Thickness(0),
                Cursor = new Cursor(StandardCursorType.Hand)
            };
            ToolTip.SetTip(copyBtn, "Copy full file path");
            AutomationProperties.SetName(copyBtn, $"Copy path for {Path.GetFileName(path)}");

            copyBtn.Click += async (_, e) =>
            {
                e.Handled = true;
                await SetClipboardAsync(path);
                ShowMsg($"Copied path: {Path.GetFileName(path)}", error: false);
            };

            string ext = Path.GetExtension(path).TrimStart('.').ToUpper();
            if (string.IsNullOrEmpty(ext)) ext = "IMG";

            var extBadge = new Border
            {
                CornerRadius = new CornerRadius(5),
                Padding = new Thickness(6, 2),
                Background = new SolidColorBrush(Color.Parse("#1E293B")),
                BorderBrush = new SolidColorBrush(Color.Parse("#22FFFFFF")),
                BorderThickness = new Thickness(1),
                Margin = new Thickness(0, 0, 6, 0),
                VerticalAlignment = VerticalAlignment.Center,
                Child = new TextBlock
                {
                    Text = ext,
                    Foreground = new SolidColorBrush(Color.Parse("#94A3B8")),
                    FontSize = 9.5,
                    FontWeight = FontWeight.Bold
                }
            };

            var fname = new TextBlock
            {
                Text = Path.GetFileName(path),
                Foreground = new SolidColorBrush(Color.Parse("#E2E8F0")),
                FontSize = 12,
                TextTrimming = TextTrimming.CharacterEllipsis,
                VerticalAlignment = VerticalAlignment.Center
            };
            ToolTip.SetTip(fname, path);

            DockPanel.SetDock(copyBtn, Dock.Right);
            DockPanel.SetDock(extBadge, Dock.Right);

            foot.Children.Add(copyBtn);
            foot.Children.Add(extBadge);
            foot.Children.Add(fname);
            footStack.Children.Add(foot);

            if (!string.IsNullOrWhiteSpace(snippet))
            {
                var snipTb = new TextBlock
                {
                    Text = snippet,
                    Foreground = new SolidColorBrush(Color.Parse("#94A3B8")),
                    FontSize = 11,
                    MaxLines = 2,
                    TextWrapping = TextWrapping.Wrap,
                    TextTrimming = TextTrimming.CharacterEllipsis
                };
                ToolTip.SetTip(snipTb, snippet);
                footStack.Children.Add(snipTb);
            }

            sp.Children.Add(footStack);
            card.Child = sp;
            parentPanel.Children.Add(card);
        }

        private async Task LoadThumbnailAsync(Image img, string path)
        {
            await _thumbGate.WaitAsync();
            try
            {
                var bmp = await Task.Run(() =>
                {
                    try
                    {
                        using var fs = File.OpenRead(path);
                        return Bitmap.DecodeToWidth(fs, 230);
                    }
                    catch { return null; }
                });
                if (bmp != null)
                    await Dispatcher.UIThread.InvokeAsync(() => img.Source = bmp);
            }
            finally
            {
                _thumbGate.Release();
            }
        }

        private async Task SetClipboardAsync(string text)
        {
            var clipboard = GetTopLevel(this)?.Clipboard;
            if (clipboard != null) await clipboard.SetTextAsync(text);
        }

        private void OpenPreview(ScanMatch match)
        {
            _previewIndex = _matches.FindIndex(m => m.FilePath == match.FilePath);
            if (_previewIndex < 0 && _matches.Count > 0) _previewIndex = 0;
            LoadPreviewAtCurrentIndex(match);
            PreviewOverlay.IsVisible = true;
        }

        private void LoadPreviewAtCurrentIndex(ScanMatch? fallbackMatch = null)
        {
            ScanMatch? current = (_previewIndex >= 0 && _previewIndex < _matches.Count)
                ? _matches[_previewIndex]
                : fallbackMatch;
            if (current == null || string.IsNullOrEmpty(current.FilePath)) return;

            PreviewTitle.Text = Path.GetFileName(current.FilePath);
            PreviewPath.Text = current.FilePath;
            _currentPreviewBoxes = current.MatchedBoxes;

            if (!string.IsNullOrWhiteSpace(current.Snippet))
            {
                PreviewSnippet.Text = $"Match: {current.Snippet}";
                PreviewSnippet.IsVisible = true;
            }
            else
            {
                PreviewSnippet.IsVisible = false;
            }

            try
            {
                PreviewImage.Source = Path.GetExtension(current.FilePath).Equals(".pdf", StringComparison.OrdinalIgnoreCase)
                    ? null
                    : new Bitmap(current.FilePath);
            }
            catch
            {
                PreviewImage.Source = null;
            }

            bool hasNav = _matches.Count > 1;
            PreviewPrevBtn.IsEnabled = hasNav;
            PreviewNextBtn.IsEnabled = hasNav;
            PreviewCounter.Text = _matches.Count > 0 ? $"{_previewIndex + 1} / {_matches.Count}" : "";

            Dispatcher.UIThread.Post(RenderHighlightBoxes, DispatcherPriority.Render);
        }

        private void PreviewCanvasHost_SizeChanged(object? sender, SizeChangedEventArgs e) => RenderHighlightBoxes();

        private void RenderHighlightBoxes()
        {
            HighlightCanvas.Children.Clear();
            if (_currentPreviewBoxes.Count == 0 || PreviewImage.Source is not Bitmap bmp) return;

            double cw = HighlightCanvas.Bounds.Width;
            double ch = HighlightCanvas.Bounds.Height;
            if (cw <= 0 || ch <= 0 || bmp.PixelSize.Width <= 0 || bmp.PixelSize.Height <= 0) return;

            double scale = Math.Min(cw / bmp.PixelSize.Width, ch / bmp.PixelSize.Height);
            double drawW = bmp.PixelSize.Width * scale;
            double drawH = bmp.PixelSize.Height * scale;
            double offsetX = (cw - drawW) / 2.0;
            double offsetY = (ch - drawH) / 2.0;

            var fill = new SolidColorBrush(Color.Parse("#448B5CF6"));
            var stroke = new SolidColorBrush(Color.Parse("#C084FC"));

            foreach (var wb in _currentPreviewBoxes)
            {
                var rect = new Rectangle
                {
                    Width = Math.Max(4, wb.W * drawW + 4),
                    Height = Math.Max(4, wb.H * drawH + 4),
                    Fill = fill,
                    Stroke = stroke,
                    StrokeThickness = 1.5,
                    RadiusX = 3,
                    RadiusY = 3
                };
                Canvas.SetLeft(rect, offsetX + wb.X * drawW - 2);
                Canvas.SetTop(rect, offsetY + wb.Y * drawH - 2);
                HighlightCanvas.Children.Add(rect);
            }
        }

        private void NavigatePreview(int delta)
        {
            if (_matches.Count == 0) return;
            _previewIndex = (_previewIndex + delta + _matches.Count) % _matches.Count;
            LoadPreviewAtCurrentIndex();
        }

        private void ClosePreview()
        {
            PreviewOverlay.IsVisible = false;
            PreviewImage.Source = null;
            HighlightCanvas.Children.Clear();
        }

        private void ClosePreview_Click(object? sender, RoutedEventArgs e) => ClosePreview();
        private void PreviewPrev_Click(object? sender, RoutedEventArgs e) => NavigatePreview(-1);
        private void PreviewNext_Click(object? sender, RoutedEventArgs e) => NavigatePreview(1);
        private void PreviewBackdrop_PointerPressed(object? sender, PointerPressedEventArgs e) => ClosePreview();
        private void PreviewModal_PointerPressed(object? sender, PointerPressedEventArgs e) => e.Handled = true;

        private async void PreviewCopyPath_Click(object? sender, RoutedEventArgs e)
        {
            if (!string.IsNullOrEmpty(PreviewPath.Text))
            {
                await SetClipboardAsync(PreviewPath.Text);
                ShowMsg($"Copied path: {Path.GetFileName(PreviewPath.Text)}", error: false);
            }
        }

        private void PreviewOpenExternal_Click(object? sender, RoutedEventArgs e)
        {
            if (!string.IsNullOrEmpty(PreviewPath.Text)) OpenFile(PreviewPath.Text);
        }

        // ── Index Settings Modal ─────────────────────────────────────────────────
        private void OpenIndexSettings_Click(object? sender, RoutedEventArgs e)
        {
            RefreshIndexStats();
            IndexModalOverlay.IsVisible = true;
        }

        private void RefreshIndexStats()
        {
            var stats = OcrCacheStore.Instance.GetStats();
            double mb = stats.DbSizeBytes / (1024.0 * 1024.0);
            StatsCountText.Text = $"Indexed files: {stats.IndexedCount:N0}";
            StatsSizeText.Text = $"Database size: {mb:F2} MB";
            StatsPathText.Text = stats.DbPath;

            string modelsDir = Path.Combine(Path.GetDirectoryName(stats.DbPath) ?? "", "models");
            bool hasOnnx = Directory.Exists(modelsDir) && Directory.GetFiles(modelsDir, "*.onnx").Length > 0;
            OnnxStatusText.Text = hasOnnx
                ? $"Visual CLIP ONNX model detected in {modelsDir}"
                : $"Optional visual search: drop a CLIP *.onnx model into {modelsDir} to enable text-free photo search.";
        }

        private void PruneCache_Click(object? sender, RoutedEventArgs e)
        {
            int removed = OcrCacheStore.Instance.PruneMissingFiles();
            RefreshIndexStats();
            ShowMsg($"Pruned {removed} missing file(s) from index.", error: false);
        }

        private void ClearCache_Click(object? sender, RoutedEventArgs e)
        {
            OcrCacheStore.Instance.ClearCache();
            RefreshIndexStats();
            ShowMsg("OCR cache cleared.", error: false);
        }

        private void CloseIndexModal_Click(object? sender, RoutedEventArgs e) => IndexModalOverlay.IsVisible = false;
        private void IndexModalBackdrop_PointerPressed(object? sender, PointerPressedEventArgs e) => IndexModalOverlay.IsVisible = false;
        private void IndexModal_PointerPressed(object? sender, PointerPressedEventArgs e) => e.Handled = true;

        // reze ma queen 🥀
        private static void OpenFile(string path)
        {
            try { Process.Start(new ProcessStartInfo { FileName = path, UseShellExecute = true }); }
            catch { }
        }

        private async void CopyPaths_Click(object? sender, RoutedEventArgs e)
        {
            if (_matches.Count == 0) return;
            var paths = new List<string>(_matches.Count);
            foreach (var m in _matches) paths.Add(m.FilePath);
            await SetClipboardAsync(string.Join(Environment.NewLine, paths));
            ShowMsg($"Copied {_matches.Count} path(s) to clipboard.", error: false);
        }

        private async void CopyPhotos_Click(object? sender, RoutedEventArgs e)
        {
            if (_matches.Count == 0) return;
            var picked = await StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions
            {
                Title = "Select destination folder",
                AllowMultiple = false
            });
            if (picked.Count == 0) return;

            string? dest = picked[0].TryGetLocalPath();
            if (string.IsNullOrEmpty(dest)) return;

            Directory.CreateDirectory(dest);
            int copied = 0, failed = 0;
            foreach (var m in _matches)
            {
                try { File.Copy(m.FilePath, Path.Combine(dest, Path.GetFileName(m.FilePath)), overwrite: true); copied++; }
                catch { failed++; }
            }
            ShowMsg(failed == 0
                ? $"Copied {copied} photo(s) to {dest}"
                : $"Copied {copied}, failed to copy {failed}.", error: failed > 0);
        }

        private async void OpenGallery_Click(object? sender, RoutedEventArgs e)
        {
            if (_matches.Count == 0) return;
            try
            {
                var paths = new List<string>(_matches.Count);
                foreach (var m in _matches) paths.Add(m.FilePath);

                string baseName = OcrScannerCore.SanitizeFileName(_activeTerm) + "_" + DateTime.Now.ToString("yyyyMMdd_HHmmss");
                string htmlPath = Path.Combine(Path.GetTempPath(), "ImgSeek_" + baseName + ".html");
                string batName = "ImgSeek_" + baseName + "_CopyFiles.bat";
                string batPath = Path.Combine(Path.GetTempPath(), batName);

                await File.WriteAllTextAsync(htmlPath, OcrScannerCore.BuildHtml(_lastResults, _activeTerm, batName), Encoding.UTF8);
                await File.WriteAllTextAsync(batPath, OcrScannerCore.BuildCopyBat(paths, _activeTerm), Encoding.UTF8);

                OpenFile(htmlPath);
                ShowMsg("HTML gallery opened in browser.", error: false);
            }
            catch (Exception ex) { ShowMsg($"Gallery error: {ex.Message}", error: true); }
        }

        private void MainWindow_DragEnter(object? sender, DragEventArgs e)
        {
            if (e.Data.Contains(DataFormats.Files)) DropOverlay.IsVisible = true;
        }

        private void MainWindow_DragOver(object? sender, DragEventArgs e)
        {
            if (e.Data.Contains(DataFormats.Files))
            {
                e.DragEffects = DragDropEffects.Copy;
                DropOverlay.IsVisible = true;
            }
            else
            {
                e.DragEffects = DragDropEffects.None;
            }
            e.Handled = true;
        }

        private void MainWindow_DragLeave(object? sender, DragEventArgs e) => DropOverlay.IsVisible = false;

        private void MainWindow_Drop(object? sender, DragEventArgs e)
        {
            DropOverlay.IsVisible = false;
            var items = e.Data.GetFiles();
            if (items == null) return;

            var validFolders = new List<string>();
            foreach (var item in items)
            {
                string? path = item.TryGetLocalPath();
                if (string.IsNullOrEmpty(path)) continue;

                if (Directory.Exists(path))
                {
                    if (!validFolders.Contains(path)) validFolders.Add(path);
                }
                else if (File.Exists(path))
                {
                    string? dir = Path.GetDirectoryName(path);
                    if (!string.IsNullOrEmpty(dir) && !validFolders.Contains(dir)) validFolders.Add(dir);
                }
            }

            if (validFolders.Count > 0)
            {
                string joined = string.Join(";", validFolders);
                FolderBox.Text = string.IsNullOrWhiteSpace(FolderBox.Text)
                    ? joined
                    : FolderBox.Text.TrimEnd(';') + ";" + joined;
                UpdateWatcher();
                ShowMsg($"Added {validFolders.Count} folder(s) via drag & drop.", error: false);
            }
        }

        private async void ExportMatches_Click(object? sender, RoutedEventArgs e)
        {
            if (_matches.Count == 0) return;

            var file = await StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
            {
                Title = "Export OCR Matches",
                SuggestedFileName = $"ImgSeek_Export_{OcrScannerCore.SanitizeFileName(_activeTerm)}",
                FileTypeChoices = new[]
                {
                    new FilePickerFileType("JSON Files") { Patterns = new[] { "*.json" } },
                    new FilePickerFileType("CSV Files") { Patterns = new[] { "*.csv" } }
                }
            });

            string? filePath = file?.TryGetLocalPath();
            if (string.IsNullOrEmpty(filePath)) return;

            try
            {
                string ext = Path.GetExtension(filePath).ToLower();
                if (ext == ".json")
                {
                    var sb = new StringBuilder();
                    sb.AppendLine("{");
                    sb.AppendLine($"  \"searchTerm\": \"{_activeTerm.Replace("\\", "\\\\").Replace("\"", "\\\"")}\",");
                    sb.AppendLine($"  \"folder\": \"{_activeFolder.Replace("\\", "\\\\").Replace("\"", "\\\"")}\",");
                    sb.AppendLine("  \"matches\": [");
                    for (int i = 0; i < _matches.Count; i++)
                    {
                        string comma = (i == _matches.Count - 1) ? "" : ",";
                        sb.AppendLine($"    \"{_matches[i].FilePath.Replace("\\", "\\\\").Replace("\"", "\\\"")}\"{comma}");
                    }
                    sb.AppendLine("  ]");
                    sb.AppendLine("}");
                    await File.WriteAllTextAsync(filePath, sb.ToString(), Encoding.UTF8);
                }
                else
                {
                    var sb = new StringBuilder();
                    sb.AppendLine("Index,FileName,Snippet,FullPath");
                    for (int i = 0; i < _matches.Count; i++)
                    {
                        string csvEscapedPath = _matches[i].FilePath.Replace("\"", "\"\"");
                        string csvEscapedSnip = _matches[i].Snippet.Replace("\"", "\"\"");
                        string name = Path.GetFileName(_matches[i].FilePath).Replace("\"", "\"\"");
                        sb.AppendLine($"{i + 1},\"{name}\",\"{csvEscapedSnip}\",\"{csvEscapedPath}\"");
                    }
                    await File.WriteAllTextAsync(filePath, sb.ToString(), Encoding.UTF8);
                }

                ShowMsg($"Exported {_matches.Count} matches to {Path.GetFileName(filePath)}", error: false);
            }
            catch (Exception ex)
            {
                ShowMsg($"Export error: {ex.Message}", error: true);
            }
        }

        // reze ma queen 🥀
        private void ShowMsg(string msg, bool error)
        {
            _msgTimer.Stop();
            MsgText.Text = msg;
            MsgBar.Background = error
                ? new SolidColorBrush(Color.Parse("#450A0A"))
                : new SolidColorBrush(Color.Parse("#064E3B"));
            MsgText.Foreground = error
                ? new SolidColorBrush(Color.Parse("#FECACA"))
                : new SolidColorBrush(Color.Parse("#A7F3D0"));
            MsgBar.IsVisible = true;

            if (!error) _msgTimer.Start();
        }

        private void HideMsg()
        {
            _msgTimer.Stop();
            MsgBar.IsVisible = false;
        }

        private void DismissMsg_Click(object? sender, RoutedEventArgs e) => HideMsg();
    }
}
