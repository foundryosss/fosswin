using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading.Tasks;
using Fosswin.Core;

namespace Fosswin.WinUI.ViewModels;

public class PackageItem
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public string Summary { get; set; } = "";
    public string Category { get; set; } = "";
    public string License { get; set; } = "";
    public string Repo { get; set; } = "";
    public string Tag { get; set; } = "";
    public string InstallType { get; set; } = "";
    public string Checksum { get; set; } = "";
    public string ReplacesText { get; set; } = "";
    public string IconUrl { get; set; } = "";
    public string OgUrl { get; set; } = "";
    public bool Installed { get; set; }
    public string InstalledTag { get; set; } = "";
    public string BrandColor { get; set; } = "#0078D4";
    public Microsoft.UI.Xaml.Visibility InstalledVisibility =>
        Installed ? Microsoft.UI.Xaml.Visibility.Visible : Microsoft.UI.Xaml.Visibility.Collapsed;

    public static PackageItem FromEntry(Entry e, Manifest manifest)
    {
        var repo = e.SourceType == "github-release" ? (string)e.Source["repo"] : "";
        var owner = repo.Split('/')[0];
        var rec = manifest.Get(e.Id);
        var pinned = e.Assets.Values.Any(a => a.Sha256 != null) || e.Source.ContainsKey("sha256");
        var relFile = e.Source.ContainsKey("checksum_asset") || e.Source.ContainsKey("sha256_url");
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
            BrandColor = Brand(e.Id),
        };
    }

    private static readonly string[] Brands =
        { "#0078D4", "#107C10", "#C42B1C", "#5C2D91", "#CA5010", "#038387", "#986F0B", "#E3008C" };

    private static string Brand(string id)
    {
        var h = 0;
        foreach (var c in id) h = (h * 31 + c) & 0x7fffffff;
        return Brands[h % Brands.Length];
    }

    public static Windows.UI.Color ParseColor(string hex)
    {
        hex = (hex ?? "#0078D4").TrimStart('#');
        if (hex.Length == 6) hex = "FF" + hex;
        return Windows.UI.Color.FromArgb(
            Convert.ToByte(hex.Substring(0, 2), 16),
            Convert.ToByte(hex.Substring(2, 2), 16),
            Convert.ToByte(hex.Substring(4, 2), 16),
            Convert.ToByte(hex.Substring(6, 2), 16));
    }
}

public class StoreViewModel
{
    public ObservableCollection<PackageItem> Packages { get; } = new();
    public ObservableCollection<string> Categories { get; } = new();
    public Microsoft.UI.Xaml.Media.Brush HeroBrush { get; private set; } =
        new Microsoft.UI.Xaml.Media.SolidColorBrush(Microsoft.UI.Colors.DodgerBlue);
    public PackageItem Hero { get; private set; } = new();
    private Dictionary<string, Entry> _entries = new();

    public async Task LoadAsync()
    {
        await Task.Run(() =>
        {
            _entries = App.CliOptions.LoadEntries();
            var manifest = Manifest.Load();
            Packages.Clear();
            foreach (var e in _entries.Values.OrderBy(e => e.Category).ThenBy(e => e.Id))
                Packages.Add(PackageItem.FromEntry(e, manifest));
            Categories.Clear();
            foreach (var c in Packages.Select(p => p.Category).Distinct().OrderBy(c => c))
                Categories.Add(c);
            if (Packages.Count > 0)
            {
                Hero = Packages[new Random().Next(Packages.Count)];
                HeroBrush = new Microsoft.UI.Xaml.Media.SolidColorBrush(PackageItem.ParseColor(Hero.BrandColor));
            }
        });
        App.Window?.RefreshCategories();
    }

    public IEnumerable<PackageItem> Filter(string category = null, string query = null)
    {
        IEnumerable<PackageItem> q = Packages;
        if (!string.IsNullOrEmpty(category)) q = q.Where(p => p.Category == category);
        if (!string.IsNullOrEmpty(query))
        {
            var lq = query.ToLowerInvariant();
            q = q.Where(p => p.Id.Contains(lq) || p.Name.ToLowerInvariant().Contains(lq)
                || p.Summary.ToLowerInvariant().Contains(lq)
                || p.ReplacesText.ToLowerInvariant().Contains(lq));
        }
        return q.ToList();
    }

    public async Task RefreshInstalledAsync()
    {
        var manifest = await Task.Run(() => Manifest.Load());
        foreach (var p in Packages)
        {
            var rec = manifest.Get(p.Id);
            p.Installed = rec != null;
            p.InstalledTag = rec != null && rec.TryGetValue("tag", out var t) ? t as string ?? "" : "";
        }
    }

    /// <summary>Runs the verified install pipeline for one package. Returns the log lines.</summary>
    public async Task<List<string>> InstallAsync(string id, bool uninstall = false)
    {
        var log = new List<string>();
        var opts = new Options
        {
            Yes = true,
            QuietProgress = true,
            Log = s => { lock (log) log.Add(s); },
        };
        opts.ExtraCatalogs.AddRange(App.CliOptions.ExtraCatalogs);
        var entries = opts.LoadEntries();
        if (!entries.TryGetValue(id, out var entry))
            throw new FosswinException($"unknown package '{id}'");
        Dictionary<string, object> record;
        if (uninstall)
        {
            var manifest = Manifest.Load();
            var rec = manifest.Get(id) ?? throw new FosswinException($"{id} is not installed");
            Installer.Uninstall(entry, rec, opts);
            manifest.Remove(id);
            manifest.Save();
            log.Add($"OK {rec["name"]} uninstalled.");
            return log;
        }
        record = await Commands.InstallOneAsync(entry, opts);
        if (record != null)
        {
            var manifest = Manifest.Load();
            manifest.Add(id, record);
            manifest.Save();
        }
        await RefreshInstalledAsync();
        return log;
    }
}
