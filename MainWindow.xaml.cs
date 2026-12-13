// reze ma queen 🥀
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Threading;
using Path = System.IO.Path;

namespace ImgSeek
{
    public partial class MainWindow : Window
    {
        private readonly List<string> _matches = new();
        private Dictionary<string, List<string>> _lastResults = new();
        private CancellationTokenSource? _cts;
        private string _activeFolder = "";
        private string _activeTerm  = "";
        private int _previewIndex = -1;
        private readonly DispatcherTimer _msgTimer = new() { Interval = TimeSpan.FromSeconds(3.5) };

        public MainWindow()
        {
            // reze ma queen 🥀
            InitializeComponent();
            
            // Set Window Icon Safely
            try
            {
                var iconUri = new Uri("pack://application:,,,/imgseek_icon.png", UriKind.RelativeOrAbsolute);
                Icon = BitmapFrame.Create(iconUri);
            }
            catch { }

            WireHints(FolderBox, FolderHintTb, ClearFolderBtn);
            WireHints(SearchBox, SearchHintTb, ClearSearchBtn);

            _msgTimer.Tick += (_, _) =>
            {
                _msgTimer.Stop();
                HideMsg();
            };

            // Register drag & drop with visual overlay feedback
            AllowDrop = true;
            DragEnter += MainWindow_DragEnter;
            DragOver  += MainWindow_DragOver;
            DragLeave += MainWindow_DragLeave;
            Drop      += MainWindow_Drop;
        }

        // ── Overlay hints & clear buttons ────────────────────────────────────────
        private static void WireHints(TextBox tb, TextBlock hint, Button clearBtn)
        {
            void Refresh()
            {
                bool empty = string.IsNullOrEmpty(tb.Text);
                hint.Visibility     = empty ? Visibility.Visible : Visibility.Collapsed;
                clearBtn.Visibility = empty ? Visibility.Collapsed : Visibility.Visible;
            }
            tb.TextChanged += (_, _) => Refresh();
            Refresh();
        }

        private void ClearFolder_Click(object sender, RoutedEventArgs e)
        {
            FolderBox.Clear();
            FolderBox.Focus();
        }

        private void ClearSearch_Click(object sender, RoutedEventArgs e)
        {
            SearchBox.Clear();
            SearchBox.Focus();
        }

        private string GetInput(TextBox tb) => tb.Text.Trim();

        // ── Keyboard Shortcuts ───────────────────────────────────────────────────
        private void Window_PreviewKeyDown(object sender, KeyEventArgs e)
        {
            if (PreviewOverlay.Visibility == Visibility.Visible)
            {
                if (e.Key == Key.Escape) { ClosePreview(); e.Handled = true; return; }
                if (e.Key == Key.Left)   { NavigatePreview(-1); e.Handled = true; return; }
                if (e.Key == Key.Right)  { NavigatePreview(1); e.Handled = true; return; }
            }

            if (Keyboard.Modifiers == ModifierKeys.Control)
            {
                if (e.Key == Key.F) { SearchBox.Focus(); SearchBox.SelectAll(); e.Handled = true; return; }
                if (e.Key == Key.O && ScanBtn.IsEnabled) { Browse_Click(this, new RoutedEventArgs()); e.Handled = true; return; }
            }

            if (e.Key == Key.Escape)
            {
                if (_cts != null && CancelBtn.IsEnabled)
                {
                    Cancel_Click(this, new RoutedEventArgs());
                    e.Handled = true;
                }
                else if (MsgBar.Visibility == Visibility.Visible)
                {
                    HideMsg();
                    e.Handled = true;
                }
            }
        }

        // ── Browse ───────────────────────────────────────────────────────────────
        private void Browse_Click(object sender, RoutedEventArgs e)
        {
            var dlg = new Microsoft.Win32.OpenFolderDialog { Title = "Select folder to scan" };
            if (dlg.ShowDialog(this) == true)
            {
                if (string.IsNullOrWhiteSpace(FolderBox.Text))
                {
                    FolderBox.Text = dlg.FolderName;
                }
                else
                {
                    FolderBox.Text = FolderBox.Text.TrimEnd(';') + ";" + dlg.FolderName;
                }
            }
        }

        // ── Scan ─────────────────────────────────────────────────────────────────
        private async void Scan_Click(object sender, RoutedEventArgs e) => await RunScanAsync();
        private async void SearchBox_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Enter) await RunScanAsync();
        }

        private async Task RunScanAsync()
        {
            // reze ma queen 🥀
            string folder = GetInput(FolderBox);
            string term   = GetInput(SearchBox);

            var folders = folder.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            if (folders.Length == 0) { ShowMsg("Please enter or drop a folder path to scan.", error: true); FolderBox.Focus(); return; }
            foreach (var f in folders)
            {
                if (!Directory.Exists(f)) { ShowMsg($"Folder not found: {f}", error: true); FolderBox.Focus(); return; }
            }
            if (string.IsNullOrWhiteSpace(term)) { ShowMsg("Please enter a search keyword.", error: true); SearchBox.Focus(); return; }

            HideMsg();
            _matches.Clear();
            _lastResults.Clear();
            ResultsStack.Children.Clear();
            _activeFolder = folder;
            _activeTerm   = term;

            EmptyState.Visibility    = Visibility.Collapsed;
            ResultsScroll.Visibility = Visibility.Visible;
            FooterBar.Visibility     = Visibility.Collapsed;
            ProgressPanel.Visibility = Visibility.Visible;
            SetControls(scanning: true);

            ProgressBar.Value   = 0;
            ProgressPct.Text    = "0%";
            ProgressStats.Text  = "Reading directory…";
            ProgressFile.Text   = "";
            MatchStats.Text     = "";

            _cts = new CancellationTokenSource();
            var token = _cts.Token;

            var progress = new Progress<ScanProgress>(p => Dispatcher.Invoke(() =>
            {
                if (token.IsCancellationRequested) return;
                ProgressFile.Text = p.CurrentFile;
                if (p.Total > 0)
                {
                    double pct = (double)p.Current / p.Total * 100;
                    if (pct > ProgressBar.Value)
                    {
                        ProgressBar.Value  = pct;
                        ProgressPct.Text   = $"{Math.Round(pct)}%";
                    }
                    ProgressStats.Text = $"Scanned {p.Current} / {p.Total}";
                }
                if (p.IsMatch && p.MatchPath != null)
                {
                    if (!_matches.Contains(p.MatchPath))
                    {
                        _matches.Add(p.MatchPath);
                    }
                    MatchStats.Text = $"{_matches.Count} match{(_matches.Count == 1 ? "" : "es")}";
                }
            }));

            try
            {
                var options = new ScanOptions
                {
                    CaseSensitive = CaseSensitiveCheck.IsChecked == true,
                    UseRegex = RegexCheck.IsChecked == true,
                    LanguageTag = null,
                    MatchAllKeywords = MatchAllCheck.IsChecked == true
                };
                var results = await Task.Run(() => OcrScannerCore.RunScanAsync(folder, term, options, progress, token), token);
                _lastResults = results;

                ProgressBar.Value  = 100;
                ProgressPct.Text   = "100%";
                ProgressFile.Text  = "Scan complete";
                ProgressStats.Text = $"Finished — {folder}";

                // Render the results grouped by keyword
                ResultsStack.Children.Clear();
                int totalMatches = 0;
                foreach (var kvp in results)
                {
                    totalMatches += kvp.Value.Count;
                }

                if (totalMatches == 0)
                {
                    ShowMsg($"No images found containing \"{term}\".", error: false);
                    EmptyTitle.Text = $"No matches for \"{term}\"";
                    EmptyMsg.Text   = "Try a different keyword, disable Match Case, or scan another folder.";
                    EmptyState.Visibility    = Visibility.Visible;
                    ResultsScroll.Visibility = Visibility.Collapsed;
                }
                else
                {
                    FooterBar.Visibility = Visibility.Visible;
                    FooterCount.Text = $"{totalMatches} match{(totalMatches == 1 ? "" : "es")}";

                    // Build flat de-duplicated list for copy/export/preview operations
                    _matches.Clear();
                    foreach (var kvp in results)
                    {
                        foreach (var path in kvp.Value)
                        {
                            if (!_matches.Contains(path))
                                _matches.Add(path);
                        }
                    }

                    // Render keyword sections in the UI
                    foreach (var kvp in results)
                    {
                        if (kvp.Value.Count == 0) continue; // Skip keywords with zero matches

                        var sectionPanel = new StackPanel { Margin = new Thickness(0, 0, 0, 24) };

                        var headerGrid = new Grid { Margin = new Thickness(8, 0, 8, 10) };
                        headerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                        headerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

                        var headerText = new TextBlock
                        {
                            Text = $"Keyword: {kvp.Key}",
                            Foreground = new SolidColorBrush(Color.FromRgb(0xC0, 0x84, 0xFC)),
                            FontSize = 14,
                            FontWeight = FontWeights.SemiBold,
                            VerticalAlignment = VerticalAlignment.Center
                        };

                        var countText = new TextBlock
                        {
                            Text = $"{kvp.Value.Count} match{(kvp.Value.Count == 1 ? "" : "es")}",
                            Foreground = new SolidColorBrush(Color.FromRgb(0x94, 0xA3, 0xB8)),
                            FontSize = 12,
                            FontWeight = FontWeights.SemiBold,
                            VerticalAlignment = VerticalAlignment.Center
                        };
                        System.Windows.Documents.Typography.SetNumeralAlignment(countText, System.Windows.FontNumeralAlignment.Tabular);

                        Grid.SetColumn(headerText, 0);
                        Grid.SetColumn(countText, 1);
                        headerGrid.Children.Add(headerText);
                        headerGrid.Children.Add(countText);
                        sectionPanel.Children.Add(headerGrid);

                        var wrap = new WrapPanel { Orientation = Orientation.Horizontal };
                        foreach (var path in kvp.Value)
                        {
                            AddImageCardToWrap(path, wrap);
                        }

                        sectionPanel.Children.Add(wrap);
                        ResultsStack.Children.Add(sectionPanel);
                    }
                }
            }
            catch (OperationCanceledException)
            {
                ProgressFile.Text = "Cancelled by user.";
                ShowMsg("Scan cancelled.", error: false);
                if (_matches.Count > 0) FooterBar.Visibility = Visibility.Visible;
                else
                {
                    EmptyTitle.Text = "Scan cancelled";
                    EmptyMsg.Text   = "Adjust your keywords or folder and run Scan again.";
                    EmptyState.Visibility = Visibility.Visible;
                    ResultsScroll.Visibility = Visibility.Collapsed;
                }
            }
            catch (Exception ex)
            {
                ShowMsg($"Error: {ex.Message}", error: true);
                EmptyTitle.Text = "Scan failed";
                EmptyMsg.Text   = "Check the folder path and permissions, then try again.";
                EmptyState.Visibility    = Visibility.Visible;
                ResultsScroll.Visibility = Visibility.Collapsed;
            }
            finally
            {
                SetControls(scanning: false);
                _cts?.Dispose();
                _cts = null;
            }
        }

        private void SetControls(bool scanning)
        {
            ScanBtn.IsEnabled   = !scanning;
            CancelBtn.IsEnabled =  scanning;
            FolderBox.IsEnabled = !scanning;
            SearchBox.IsEnabled = !scanning;
        }

        // ── Cancel ───────────────────────────────────────────────────────────────
        private void Cancel_Click(object sender, RoutedEventArgs e)
        {
            _cts?.Cancel();
            CancelBtn.IsEnabled = false;
            ProgressFile.Text   = "Cancelling…";
        }

        // ── Image card ───────────────────────────────────────────────────────────
        private void AddImageCardToWrap(string path, WrapPanel parentPanel)
        {
            var normalBorder = new SolidColorBrush(Color.FromArgb(0x1A, 0xFF, 0xFF, 0xFF));
            var hoverBorder  = new SolidColorBrush(Color.FromRgb(0x8B, 0x5C, 0xF6));
            var focusBorder  = new SolidColorBrush(Color.FromRgb(0xC0, 0x84, 0xFC));

            var card = new Border
            {
                Width = 212,
                Margin = new Thickness(7),
                CornerRadius = new CornerRadius(12),
                Background = new SolidColorBrush(Color.FromRgb(0x0F, 0x17, 0x2A)),
                BorderBrush = normalBorder,
                BorderThickness = new Thickness(1),
                Cursor = Cursors.Hand,
                ClipToBounds = true,
                Focusable = true,
                FocusVisualStyle = null,
                Opacity = 0,
                RenderTransformOrigin = new Point(0.5, 0.5)
            };
            AutomationProperties.SetName(card, $"Preview {Path.GetFileName(path)}");

            var tt = new TranslateTransform();
            card.RenderTransform = tt;

            var fadeIn = new DoubleAnimation(0, 1, new Duration(TimeSpan.FromMilliseconds(220))) { EasingFunction = new CubicEase() };
            var slideIn = new DoubleAnimation(10, 0, new Duration(TimeSpan.FromMilliseconds(220))) { EasingFunction = new CubicEase() };
            card.BeginAnimation(UIElement.OpacityProperty, fadeIn);
            tt.BeginAnimation(TranslateTransform.YProperty, slideIn);

            var sp = new StackPanel();

            // Thumbnail
            var img = new Image { Height = 160, Stretch = Stretch.UniformToFill };
            try
            {
                var bmp = new BitmapImage();
                bmp.BeginInit();
                bmp.UriSource = new Uri(path);
                bmp.DecodePixelWidth = 220;
                bmp.CacheOption = BitmapCacheOption.OnLoad;
                bmp.EndInit();
                img.Source = bmp;
            }
            catch { /* placeholder on failure */ }

            // Hover overlay
            var overlay = new Border
            {
                Background = new SolidColorBrush(Color.FromArgb(0x99, 0x07, 0x0B, 0x14)),
                Opacity = 0,
                IsHitTestVisible = false
            };
            var previewPill = new Border
            {
                Background = new SolidColorBrush(Color.FromRgb(0x8B, 0x5C, 0xF6)),
                CornerRadius = new CornerRadius(6),
                Padding = new Thickness(10, 5, 10, 5),
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment   = VerticalAlignment.Center,
                Child = new TextBlock
                {
                    Text = "Quick Preview",
                    Foreground = Brushes.White,
                    FontSize = 11.5,
                    FontWeight = FontWeights.SemiBold
                }
            };
            overlay.Child = previewPill;

            var imgGrid = new Grid { Height = 160, Background = new SolidColorBrush(Color.FromRgb(0x07, 0x0B, 0x14)) };
            imgGrid.Children.Add(img);
            imgGrid.Children.Add(overlay);
            sp.Children.Add(imgGrid);

            card.MouseEnter += (_, _) =>
            {
                if (!card.IsKeyboardFocused) card.BorderBrush = hoverBorder;
                overlay.Opacity = 1;
            };
            card.MouseLeave += (_, _) =>
            {
                card.BorderBrush = card.IsKeyboardFocused ? focusBorder : normalBorder;
                overlay.Opacity = 0;
            };
            card.GotKeyboardFocus += (_, _) =>
            {
                card.BorderBrush = focusBorder;
                card.BorderThickness = new Thickness(2);
            };
            card.LostKeyboardFocus += (_, _) =>
            {
                card.BorderBrush = normalBorder;
                card.BorderThickness = new Thickness(1);
            };
            card.MouseLeftButtonUp += (_, _) => OpenPreview(path);
            card.KeyDown += (_, e) =>
            {
                if (e.Key == Key.Enter || e.Key == Key.Space)
                {
                    OpenPreview(path);
                    e.Handled = true;
                }
            };

            // Footer
            var foot = new DockPanel { Margin = new Thickness(10, 8, 10, 10) };

            var copyBtn = new Button
            {
                Content = "Copy",
                FontSize = 11,
                FontWeight = FontWeights.SemiBold,
                Padding = new Thickness(10, 4, 10, 4),
                Background = new SolidColorBrush(Color.FromRgb(0x1E, 0x29, 0x3B)),
                Foreground = new SolidColorBrush(Color.FromRgb(0xE2, 0xE8, 0xF0)),
                BorderThickness = new Thickness(0),
                Cursor = Cursors.Hand,
                ToolTip = "Copy full file path"
            };
            AutomationProperties.SetName(copyBtn, $"Copy path for {Path.GetFileName(path)}");

            // Apply rounded template to card copy button
            var btnBorderFactory = new FrameworkElementFactory(typeof(Border));
            btnBorderFactory.Name = "Bd";
            btnBorderFactory.SetValue(Border.BackgroundProperty, new TemplateBindingExtension(Button.BackgroundProperty));
            btnBorderFactory.SetValue(Border.CornerRadiusProperty, new CornerRadius(6));
            btnBorderFactory.SetValue(Border.PaddingProperty, new TemplateBindingExtension(Button.PaddingProperty));
            var contentFactory = new FrameworkElementFactory(typeof(ContentPresenter));
            contentFactory.SetValue(ContentPresenter.HorizontalAlignmentProperty, HorizontalAlignment.Center);
            contentFactory.SetValue(ContentPresenter.VerticalAlignmentProperty, VerticalAlignment.Center);
            btnBorderFactory.AppendChild(contentFactory);
            copyBtn.Template = new ControlTemplate(typeof(Button)) { VisualTree = btnBorderFactory };

            var copyNormalBg = new SolidColorBrush(Color.FromRgb(0x1E, 0x29, 0x3B));
            var copyHoverBg  = new SolidColorBrush(Color.FromRgb(0x33, 0x41, 0x55));
            copyBtn.MouseEnter += (_, _) => copyBtn.Background = copyHoverBg;
            copyBtn.MouseLeave += (_, _) => copyBtn.Background = copyNormalBg;
            copyBtn.Click += (_, e) =>
            {
                e.Handled = true;
                Clipboard.SetText(path);
                ShowMsg($"Copied path: {Path.GetFileName(path)}", error: false);
            };

            // Neutral extension badge (coherent monochrome slate)
            string ext = Path.GetExtension(path).TrimStart('.').ToUpper();
            if (string.IsNullOrEmpty(ext)) ext = "IMG";

            var extBadge = new Border
            {
                CornerRadius = new CornerRadius(5),
                Padding = new Thickness(6, 2, 6, 2),
                Background = new SolidColorBrush(Color.FromRgb(0x1E, 0x29, 0x3B)),
                BorderBrush = new SolidColorBrush(Color.FromArgb(0x22, 0xFF, 0xFF, 0xFF)),
                BorderThickness = new Thickness(1),
                Margin = new Thickness(0, 0, 6, 0),
                VerticalAlignment = VerticalAlignment.Center,
                Child = new TextBlock
                {
                    Text = ext,
                    Foreground = new SolidColorBrush(Color.FromRgb(0x94, 0xA3, 0xB8)),
                    FontSize = 9.5,
                    FontWeight = FontWeights.Bold
                }
            };

            var fname = new TextBlock
            {
                Text = Path.GetFileName(path),
                Foreground = new SolidColorBrush(Color.FromRgb(0xE2, 0xE8, 0xF0)),
                FontSize = 12,
                TextTrimming = TextTrimming.CharacterEllipsis,
                VerticalAlignment = VerticalAlignment.Center,
                ToolTip = path
            };

            DockPanel.SetDock(copyBtn, Dock.Right);
            DockPanel.SetDock(extBadge, Dock.Right);

            foot.Children.Add(copyBtn);
            foot.Children.Add(extBadge);
            foot.Children.Add(fname);
            sp.Children.Add(foot);

            card.Child = sp;
            parentPanel.Children.Add(card);
        }

        // ── In-App Preview Lightbox ──────────────────────────────────────────────
        private void OpenPreview(string path)
        {
            _previewIndex = _matches.IndexOf(path);
            if (_previewIndex < 0 && _matches.Count > 0) _previewIndex = 0;
            LoadPreviewAtCurrentIndex(path);
            PreviewOverlay.Visibility = Visibility.Visible;
        }

        private void LoadPreviewAtCurrentIndex(string? fallbackPath = null)
        {
            string? path = (_previewIndex >= 0 && _previewIndex < _matches.Count)
                ? _matches[_previewIndex]
                : fallbackPath;
            if (string.IsNullOrEmpty(path)) return;

            PreviewTitle.Text = Path.GetFileName(path);
            PreviewPath.Text  = path;

            try
            {
                var bmp = new BitmapImage();
                bmp.BeginInit();
                bmp.UriSource = new Uri(path);
                bmp.CacheOption = BitmapCacheOption.OnLoad;
                bmp.EndInit();
                PreviewImage.Source = bmp;
            }
            catch
            {
                PreviewImage.Source = null;
            }

            bool hasNav = _matches.Count > 1;
            PreviewPrevBtn.IsEnabled = hasNav;
            PreviewNextBtn.IsEnabled = hasNav;
            PreviewCounter.Text = _matches.Count > 0
                ? $"{_previewIndex + 1} / {_matches.Count}"
                : "";
        }

        private void NavigatePreview(int delta)
        {
            if (_matches.Count == 0) return;
            _previewIndex = (_previewIndex + delta + _matches.Count) % _matches.Count;
            LoadPreviewAtCurrentIndex();
        }

        private void ClosePreview()
        {
            PreviewOverlay.Visibility = Visibility.Collapsed;
            PreviewImage.Source = null;
        }

        private void ClosePreview_Click(object sender, RoutedEventArgs e) => ClosePreview();
        private void PreviewPrev_Click(object sender, RoutedEventArgs e) => NavigatePreview(-1);
        private void PreviewNext_Click(object sender, RoutedEventArgs e) => NavigatePreview(1);
        private void PreviewBackdrop_MouseDown(object sender, MouseButtonEventArgs e) => ClosePreview();
        private void PreviewModal_MouseDown(object sender, MouseButtonEventArgs e) => e.Handled = true;

        private void PreviewCopyPath_Click(object sender, RoutedEventArgs e)
        {
            if (!string.IsNullOrEmpty(PreviewPath.Text))
            {
                Clipboard.SetText(PreviewPath.Text);
                ShowMsg($"Copied path: {Path.GetFileName(PreviewPath.Text)}", error: false);
            }
        }

        private void PreviewOpenExternal_Click(object sender, RoutedEventArgs e)
        {
            if (!string.IsNullOrEmpty(PreviewPath.Text))
            {
                OpenFile(PreviewPath.Text);
            }
        }

        // reze ma queen 🥀
        private static void OpenFile(string path)
        {
            try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo { FileName = path, UseShellExecute = true }); }
            catch { /* ignore */ }
        }

        // ── Footer actions ───────────────────────────────────────────────────────
        private void CopyPaths_Click(object sender, RoutedEventArgs e)
        {
            if (_matches.Count == 0) return;
            Clipboard.SetText(string.Join(Environment.NewLine, _matches));
            ShowMsg($"Copied {_matches.Count} path(s) to clipboard.", error: false);
        }

        private void CopyPhotos_Click(object sender, RoutedEventArgs e)
        {
            if (_matches.Count == 0) return;
            var dlg = new Microsoft.Win32.OpenFolderDialog { Title = "Select destination folder" };
            if (dlg.ShowDialog(this) != true) return;

            string dest = dlg.FolderName;
            Directory.CreateDirectory(dest);
            int copied = 0, failed = 0;
            foreach (var p in _matches)
            {
                try { File.Copy(p, Path.Combine(dest, Path.GetFileName(p)), overwrite: true); copied++; }
                catch { failed++; }
            }
            ShowMsg(failed == 0
                ? $"Copied {copied} photo(s) to {dest}"
                : $"Copied {copied}, failed to copy {failed}.", error: failed > 0);
        }

        private async void OpenGallery_Click(object sender, RoutedEventArgs e)
        {
            if (_matches.Count == 0) return;
            try
            {
                string baseName = OcrScannerCore.SanitizeFileName(_activeTerm) + "_" + DateTime.Now.ToString("yyyyMMdd_HHmmss");
                string htmlPath = Path.Combine(Path.GetTempPath(), "ImgSeek_" + baseName + ".html");
                string batName  = "ImgSeek_" + baseName + "_CopyFiles.bat";
                string batPath  = Path.Combine(Path.GetTempPath(), batName);

                await File.WriteAllTextAsync(htmlPath, OcrScannerCore.BuildHtml(_lastResults, _activeTerm, batName), Encoding.UTF8);
                await File.WriteAllTextAsync(batPath,  OcrScannerCore.BuildCopyBat(_matches, _activeTerm),       Encoding.UTF8);

                System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo { FileName = htmlPath, UseShellExecute = true });
                ShowMsg("HTML gallery opened in browser.", error: false);
            }
            catch (Exception ex) { ShowMsg($"Gallery error: {ex.Message}", error: true); }
        }

        // ── Drag & Drop ──────────────────────────────────────────────────────────
        private void MainWindow_DragEnter(object sender, DragEventArgs e)
        {
            if (e.Data.GetDataPresent(DataFormats.FileDrop))
            {
                DropOverlay.Visibility = Visibility.Visible;
            }
        }

        private void MainWindow_DragOver(object sender, DragEventArgs e)
        {
            if (e.Data.GetDataPresent(DataFormats.FileDrop))
            {
                e.Effects = DragDropEffects.Copy;
                DropOverlay.Visibility = Visibility.Visible;
            }
            else
            {
                e.Effects = DragDropEffects.None;
            }
            e.Handled = true;
        }

        private void MainWindow_DragLeave(object sender, DragEventArgs e)
        {
            DropOverlay.Visibility = Visibility.Collapsed;
        }

        private void MainWindow_Drop(object sender, DragEventArgs e)
        {
            DropOverlay.Visibility = Visibility.Collapsed;
            if (e.Data.GetDataPresent(DataFormats.FileDrop))
            {
                string[] files = (string[])e.Data.GetData(DataFormats.FileDrop);
                var validFolders = new List<string>();
                foreach (var path in files)
                {
                    if (Directory.Exists(path))
                    {
                        if (!validFolders.Contains(path))
                            validFolders.Add(path);
                    }
                    else if (File.Exists(path))
                    {
                        string? dir = Path.GetDirectoryName(path);
                        if (!string.IsNullOrEmpty(dir) && !validFolders.Contains(dir))
                        {
                            validFolders.Add(dir);
                        }
                    }
                }

                // reze ma queen 🥀
                if (validFolders.Count > 0)
                {
                    string joined = string.Join(";", validFolders);
                    if (string.IsNullOrWhiteSpace(FolderBox.Text))
                    {
                        FolderBox.Text = joined;
                    }
                    else
                    {
                        FolderBox.Text = FolderBox.Text.TrimEnd(';') + ";" + joined;
                    }
                    ShowMsg($"Added {validFolders.Count} folder(s) via drag & drop.", error: false);
                }
            }
        }

        // ── Export Matches ───────────────────────────────────────────────────────
        private void ExportMatches_Click(object sender, RoutedEventArgs e)
        {
            if (_matches.Count == 0) return;

            var dlg = new Microsoft.Win32.SaveFileDialog
            {
                Title = "Export OCR Matches",
                Filter = "JSON Files (*.json)|*.json|CSV Files (*.csv)|*.csv",
                FileName = $"ImgSeek_Export_{OcrScannerCore.SanitizeFileName(_activeTerm)}"
            };

            if (dlg.ShowDialog(this) == true)
            {
                try
                {
                    string ext = Path.GetExtension(dlg.FileName).ToLower();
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
                            sb.AppendLine($"    \"{_matches[i].Replace("\\", "\\\\").Replace("\"", "\\\"")}\"{comma}");
                        }
                        sb.AppendLine("  ]");
                        sb.AppendLine("}");
                        File.WriteAllText(dlg.FileName, sb.ToString(), Encoding.UTF8);
                    }
                    else if (ext == ".csv")
                    {
                        var sb = new StringBuilder();
                        sb.AppendLine("Index,FileName,FullPath");
                        for (int i = 0; i < _matches.Count; i++)
                        {
                            string csvEscapedPath = _matches[i].Replace("\"", "\"\"");
                            string name = Path.GetFileName(_matches[i]).Replace("\"", "\"\"");
                            sb.AppendLine($"{i + 1},\"{name}\",\"{csvEscapedPath}\"");
                        }
                        File.WriteAllText(dlg.FileName, sb.ToString(), Encoding.UTF8);
                    }

                    ShowMsg($"Exported {_matches.Count} matches to {Path.GetFileName(dlg.FileName)}", error: false);
                }
                catch (Exception ex)
                {
                    ShowMsg($"Export error: {ex.Message}", error: true);
                }
            }
        }

        // reze ma queen 🥀
        private void ShowMsg(string msg, bool error)
        {
            _msgTimer.Stop();
            MsgText.Text      = msg;
            MsgBar.Background = error
                ? new SolidColorBrush(Color.FromRgb(0x45, 0x0A, 0x0A))
                : new SolidColorBrush(Color.FromRgb(0x06, 0x4E, 0x3B));
            MsgText.Foreground = error
                ? new SolidColorBrush(Color.FromRgb(0xFE, 0xCA, 0xCA))
                : new SolidColorBrush(Color.FromRgb(0xA7, 0xF3, 0xD0));
            MsgBar.Visibility = Visibility.Visible;

            if (!error)
            {
                _msgTimer.Start();
            }
        }
        private void HideMsg()
        {
            _msgTimer.Stop();
            MsgBar.Visibility = Visibility.Collapsed;
        }
        private void DismissMsg_Click(object sender, RoutedEventArgs e) => HideMsg();
    }
}
