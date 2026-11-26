using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Fosswin.Core;

namespace Fosswin.Wpf
{
    /// <summary>
    /// WPF store front-end (net48 -> Windows 7/8/10). All installs go through
    /// Fosswin.Core's verified pipeline (GitHub release -> SHA-256 -> install).
    /// </summary>
    public partial class MainWindow : Window
    {
        private Dictionary<string, Entry> _entries = new Dictionary<string, Entry>();
        private List<PackageItem> _items = new List<PackageItem>();
        private readonly Options _opts = new Options { Yes = true, QuietProgress = true };

        public MainWindow()
        {
            InitializeComponent();
            Loaded += async (_, _) => await LoadAsync();
        }

        private async Task LoadAsync()
        {
            await Task.Run(() => _entries = _opts.LoadEntries());
            var manifest = Manifest.Load();
            _items = _entries.Values
                .OrderBy(e => e.Category).ThenBy(e => e.Id)
                .Select(e => PackageItem.FromEntry(e, manifest))
                .ToList();
            CatList.ItemsSource = _items.Select(p => p.Category).Distinct().OrderBy(c => c).ToList();
            RenderHome();
        }

        private void OnNav(object sender, RoutedEventArgs e)
        {
            var tag = (string)((Button)sender).Tag;
            if (tag == "home") RenderHome();
            else if (tag == "all") RenderGrid(_items, "All apps");
            else if (tag == "installed")
            {
                var manifest = Manifest.Load();
                var mine = _items.Where(p => manifest.Get(p.Id) != null).ToList();
                RenderGrid(mine, "Installed");
            }
        }

        private void OnSearch(object sender, TextChangedEventArgs e)
        {
            var q = SearchBox.Text.Trim().ToLowerInvariant();
            if (q.Length < 2) { RenderHome(); return; }
            var hits = _items.Where(p =>
                p.Id.Contains(q) || p.Name.ToLowerInvariant().Contains(q) ||
                p.Summary.ToLowerInvariant().Contains(q) || p.ReplacesText.ToLowerInvariant().Contains(q)).ToList();
            RenderGrid(hits, $"Results for “{SearchBox.Text.Trim()}”");
        }

        private void RenderHome()
        {
            ContentPanel.Children.Clear();
            var hero = _items.FirstOrDefault();
            if (hero != null)
            {
                var heroPanel = new Border
                {
                    CornerRadius = new CornerRadius(8),
                    Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hero.BrandColor)),
                    Margin = new Thickness(0, 0, 0, 24),
                    Padding = new Thickness(32),
                };
                var hs = new StackPanel { MaxWidth = 460 };
                hs.Children.Add(new TextBlock { Text = "FEATURED FREE ALTERNATIVE", Foreground = Brushes.White, Opacity = 0.85, FontSize = 11, FontWeight = FontWeights.Bold });
                hs.Children.Add(new TextBlock { Text = hero.Name, Foreground = Brushes.White, FontSize = 28, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 6, 0, 6) });
                hs.Children.Add(new TextBlock { Text = hero.Summary, Foreground = Brushes.White, Opacity = 0.92, FontSize = 13, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 12) });
                var hb = new Button { Content = hero.Installed ? "Open" : "Get", Style = (Style)FindResource("GetButton") };
                hb.Click += (_, _) => OpenDetail(hero.Id);
                hs.Children.Add(hb);
                heroPanel.Child = hs;
                ContentPanel.Children.Add(heroPanel);
            }
            ContentPanel.Children.Add(new TextBlock { Text = "Top free alternatives to paid software", FontSize = 18, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 12) });
            RenderCards(_items);
        }

        private void RenderGrid(List<PackageItem> items, string title)
        {
            ContentPanel.Children.Clear();
            ContentPanel.Children.Add(new TextBlock { Text = title, FontSize = 22, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 14) });
            if (items.Count == 0)
            {
                ContentPanel.Children.Add(new TextBlock { Text = "No packages found.", Opacity = 0.6 });
                return;
            }
            RenderCards(items);
        }

        private void RenderCards(List<PackageItem> items)
        {
            var wrap = new WrapPanel();
            foreach (var p in items)
            {
                var card = new Border { Style = (Style)FindResource("Card"), Cursor = System.Windows.Input.Cursors.Hand };
                var sp = new StackPanel();
                var top = new StackPanel { Orientation = Orientation.Horizontal };
                var tile = new Border
                {
                    Width = 48, Height = 48, CornerRadius = new CornerRadius(10),
                    Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString(p.BrandColor)),
                };
                if (!string.IsNullOrEmpty(p.IconUrl))
                {
                    try { tile.Child = new Image { Source = new BitmapImage(new Uri(p.IconUrl)), Width = 48, Height = 48 }; }
                    catch { tile.Child = new TextBlock { Text = p.Name.Substring(0, 1).ToUpper(), Foreground = Brushes.White, FontSize = 22, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center }; }
                }
                else
                {
                    tile.Child = new TextBlock { Text = p.Name.Substring(0, 1).ToUpper(), Foreground = Brushes.White, FontSize = 22, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
                }
                var nameCol = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(10, 0, 0, 0) };
                nameCol.Children.Add(new TextBlock { Text = p.Name, FontWeight = FontWeights.SemiBold, FontSize = 14 });
                nameCol.Children.Add(new TextBlock { Text = p.Category + " · " + p.License, FontSize = 11, Opacity = 0.7 });
                top.Children.Add(tile);
                top.Children.Add(nameCol);
                sp.Children.Add(top);
                sp.Children.Add(new TextBlock { Text = p.Summary, FontSize = 12, Opacity = 0.8, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 6), TextTrimming = TextTrimming.CharacterEllipsis });
                sp.Children.Add(new TextBlock { Text = "Replaces: " + p.ReplacesText, FontSize = 11, Opacity = 0.65, TextTrimming = TextTrimming.CharacterEllipsis });
                if (p.Installed)
                    sp.Children.Add(new TextBlock { Text = "✓ Installed", FontSize = 12, FontWeight = FontWeights.SemiBold, Foreground = new SolidColorBrush(Color.FromRgb(0x10, 0x7C, 0x10)), Margin = new Thickness(0, 4, 0, 0) });
                card.Child = sp;
                card.MouseLeftButtonUp += (_, _) => OpenDetail(p.Id);
                wrap.Children.Add(card);
            }
            ContentPanel.Children.Add(wrap);
        }

        private void OpenDetail(string id)
        {
            var p = _items.FirstOrDefault(x => x.Id == id);
            if (p == null) return;
            ContentPanel.Children.Clear();
            var back = new Button { Content = "‹ Back", BorderThickness = new Thickness(0), Background = Brushes.Transparent, Foreground = (SolidColorBrush)FindResource("AccentBrush"), HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 0, 0, 14) };
            back.Click += (_, _) => RenderHome();
            ContentPanel.Children.Add(back);

            var head = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 6) };
            var tile = new Border { Width = 96, Height = 96, CornerRadius = new CornerRadius(18), Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString(p.BrandColor)) };
            if (!string.IsNullOrEmpty(p.IconUrl))
            {
                try { tile.Child = new Image { Source = new BitmapImage(new Uri(p.IconUrl)), Width = 96, Height = 96 }; } catch { }
            }
            head.Children.Add(tile);
            var col = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(20, 0, 0, 0) };
            col.Children.Add(new TextBlock { Text = p.Name, FontSize = 26, FontWeight = FontWeights.SemiBold });
            col.Children.Add(new TextBlock { Text = $"{p.Repo}  ·  {p.License}  ·  {p.Category}  ·  {(p.Tag.Length > 0 ? "version " + p.Tag : "latest release")}", FontSize = 13, Opacity = 0.75, Margin = new Thickness(0, 4, 0, 0) });
            head.Children.Add(col);
            ContentPanel.Children.Add(head);

            var actions = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 16, 0, 8) };
            var btn = new Button { Style = (Style)FindResource("GetButton") };
            void RefreshBtn() => btn.Content = p.Installed ? $"✓ Installed ({p.InstalledTag}) — Uninstall" : "Get — free";
            RefreshBtn();
            var progress = new ProgressBar { IsIndeterminate = true, Width = 200, Height = 4, Visibility = Visibility.Collapsed, Margin = new Thickness(12, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
            var log = new TextBox { IsReadOnly = true, Height = 130, Margin = new Thickness(0, 8, 0, 10), FontFamily = new FontFamily("Consolas"), FontSize = 11, Visibility = Visibility.Collapsed, TextWrapping = TextWrapping.Wrap, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
            btn.Click += async (_, _) =>
            {
                btn.IsEnabled = false;
                progress.Visibility = Visibility.Visible;
                log.Visibility = Visibility.Visible;
                log.Text = "";
                try
                {
                    var lines = await Task.Run(() => InstallOrUninstall(p.Id, p.Installed, log));
                    log.Text = string.Join("\n", lines);
                    var manifest = Manifest.Load();
                    p.Installed = manifest.Get(p.Id) != null;
                    p.InstalledTag = p.Installed && manifest.Get(p.Id).TryGetValue("tag", out var t) ? t as string ?? "" : "";
                    RefreshBtn();
                }
                catch (Exception ex)
                {
                    log.Text += "\nerror: " + ex.Message;
                }
                finally
                {
                    progress.Visibility = Visibility.Collapsed;
                    btn.IsEnabled = true;
                }
            };
            actions.Children.Add(btn);
            actions.Children.Add(progress);
            ContentPanel.Children.Add(actions);
            ContentPanel.Children.Add(log);

            ContentPanel.Children.Add(new TextBlock { Text = "Replaces paid software: " + p.ReplacesText, FontSize = 13, Margin = new Thickness(0, 6, 0, 14) });
            ContentPanel.Children.Add(new TextBlock { Text = "About", FontSize = 15, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 6) });
            ContentPanel.Children.Add(new TextBlock { Text = p.Summary, FontSize = 13, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 14) });
            if (!string.IsNullOrEmpty(p.OgUrl))
            {
                ContentPanel.Children.Add(new TextBlock { Text = "Screenshot (GitHub)", FontSize = 15, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 6) });
                try
                {
                    ContentPanel.Children.Add(new Image { Source = new BitmapImage(new Uri(p.OgUrl)), Height = 160, Stretch = Stretch.Uniform, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 0, 0, 14) });
                }
                catch { }
            }
            ContentPanel.Children.Add(new TextBlock
            {
                Text = $"Publisher: {p.Repo}\nInstall type: {p.InstallType}\nVerification: SHA-256 {p.Checksum}",
                FontSize = 12, Opacity = 0.8, TextWrapping = TextWrapping.Wrap,
            });
        }

        private List<string> InstallOrUninstall(string id, bool uninstall, TextBox log)
        {
            var lines = new List<string>();
            var opts = new Options { Yes = true, QuietProgress = true, Log = s => { lock (lines) lines.Add(s); } };
            if (uninstall)
            {
                var manifest = Manifest.Load();
                var rec = manifest.Get(id);
                if (rec == null) throw new FosswinException(id + " is not installed");
                _entries.TryGetValue(id, out var entry);
                Installer.Uninstall(entry, rec, opts);
                manifest.Remove(id);
                manifest.Save();
                lines.Add("OK uninstalled.");
                return lines;
            }
            var record = Commands.InstallOneAsync(_entries[id], opts).GetAwaiter().GetResult();
            if (record != null)
            {
                var manifest = Manifest.Load();
                manifest.Add(id, record);
                manifest.Save();
            }
            return lines;
        }
    }

    public class PackageItem
    {
        public string Id, Name, Summary, Category, License, Repo, Tag, InstallType, Checksum, ReplacesText, IconUrl, OgUrl, BrandColor, InstalledTag;
        public bool Installed;

        public static PackageItem FromEntry(Entry e, Manifest manifest)
        {
            var repo = e.SourceType == "github-release" ? (string)e.Source["repo"] : "";
            var owner = repo.Split('/')[0];
            var rec = manifest.Get(e.Id);
            var pinned = e.Assets.Count > 0 && e.Assets.Values.Any(a => a.Sha256 != null) || e.Source.ContainsKey("sha256");
            var relFile = e.Source.ContainsKey("checksum_asset") || e.Source.ContainsKey("sha256_url");
            var h = 0;
            foreach (var c in e.Id) h = (h * 31 + c) & 0x7fffffff;
            var brands = new[] { "#0078D4", "#107C10", "#C42B1C", "#5C2D91", "#CA5010", "#038387", "#986F0B", "#E3008C" };
            return new PackageItem
            {
                Id = e.Id,
                Name = e.Name,
                Summary = e.Summary,
                Category = e.Category,
                License = e.License,
                Repo = repo,
                Tag = e.Source.TryGetValue("tag", out var t) ? t as string ?? "" : "",
                InstallType = e.InstallType,
                Checksum = pinned ? "pinned sha256" : relFile ? "release checksum file" : "none",
                ReplacesText = e.Replaces.Count > 0 ? string.Join(", ", e.Replaces) : "—",
                IconUrl = repo.Length > 0 ? $"https://github.com/{owner}.png?size=128" : "",
                OgUrl = repo.Length > 0 ? $"https://opengraph.githubassets.com/1/{repo}" : "",
                Installed = rec != null,
                InstalledTag = rec != null && rec.TryGetValue("tag", out var rt) ? rt as string ?? "" : "",
                BrandColor = brands[h % brands.Length],
            };
        }
    }
}
