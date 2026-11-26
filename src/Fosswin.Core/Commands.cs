using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;

namespace Fosswin.Core
{
    public class Options
    {
        public bool Yes;
        public bool DryRun;
        public bool AllowUnverified;
        public string Arch = "x64";
        public List<string> ExtraCatalogs = new List<string>();
        public bool QuietProgress;
        public Action<string> Log = Console.WriteLine;

        public Dictionary<string, Entry> LoadEntries()
        {
            var dirs = new List<string> { Paths.DefaultCatalogDir() };
            dirs.AddRange(ExtraCatalogs);
            return Catalog.Load(dirs.ToArray());
        }
    }

    public static class Commands
    {
        public static async Task<Dictionary<string, object>> InstallOneAsync(Entry entry, Options opts)
        {
            var resolved = await GitHub.ResolveAsync(entry, opts.Arch);
            opts.Log(resolved.Repo.Length > 0
                ? $"-> {entry.Name} ({resolved.Repo}@{resolved.Tag})"
                : $"-> {entry.Name}");
            opts.Log($"   asset: {resolved.AssetName}" +
                (resolved.Size > 0 ? $" ({resolved.Size / (1 << 20)} MiB)" : ""));
            var checksumSrc = resolved.PinnedSha256 != null ? "pinned sha256"
                : resolved.ChecksumUrl != null ? "release checksum file" : "NONE";
            opts.Log($"   checksum source: {checksumSrc}");
            if (!opts.Yes && !opts.DryRun)
            {
                Console.Write($"Install {entry.Name}? [y/N] ");
                var answer = (Console.ReadLine() ?? "").Trim().ToLowerInvariant();
                if (answer != "y" && answer != "yes")
                {
                    opts.Log("   skipped.");
                    return null;
                }
            }
            Paths.EnsureDirs();
            var dest = System.IO.Path.Combine(Paths.CacheDir(), resolved.AssetName);
            var expected = await Installer.ExpectedSha256Async(resolved, opts.AllowUnverified);
            if (File.Exists(dest) && expected != null && Checksum.Sha256File(dest) == expected)
            {
                opts.Log($"   using cached {System.IO.Path.GetFileName(dest)} (checksum ok)");
                Installer.VerifyFile(dest, resolved, opts.AllowUnverified);
                return Installer.Install(entry, resolved, dest, opts);
            }
            opts.Log($"   downloading {resolved.DownloadUrl}");
            IProgress<string> progress = opts.QuietProgress ? null : new Progress<string>(opts.Log);
            await Downloader.DownloadAsync(resolved.DownloadUrl, dest, expected, progress);
            Installer.VerifyFile(dest, resolved, opts.AllowUnverified);
            opts.Log("   checksum verified");
            var record = Installer.Install(entry, resolved, dest, opts);
            record["id"] = entry.Id;
            return record;
        }

        public static async Task<int> CmdInstallAsync(string[] ids, Options opts)
        {
            var entries = opts.LoadEntries();
            var manifest = Manifest.Load();
            var failures = new List<string>();
            foreach (var pid in ids)
            {
                var entry = entries.TryGetValue(pid, out var e) ? e : null;
                if (entry == null)
                {
                    Console.Error.WriteLine($"!! unknown package '{pid}' (see `fosswin list`)");
                    failures.Add(pid);
                    continue;
                }
                try
                {
                    var record = await InstallOneAsync(entry, opts);
                    if (record != null && !opts.DryRun)
                    {
                        manifest.Add(pid, record);
                        manifest.Save();
                    }
                    if (record != null)
                        opts.Log($"OK {entry.Name} installed." + (opts.DryRun ? " (dry-run, nothing changed)" : ""));
                }
                catch (FosswinException ex)
                {
                    Console.Error.WriteLine($"!! {pid}: {ex.Message}");
                    failures.Add(pid);
                }
            }
            return failures.Count > 0 ? 1 : 0;
        }

        public static int CmdUninstall(string[] ids, Options opts)
        {
            var entries = opts.LoadEntries();
            var manifest = Manifest.Load();
            var failures = new List<string>();
            foreach (var pid in ids)
            {
                var record = manifest.Get(pid);
                if (record == null)
                {
                    Console.Error.WriteLine($"!! {pid} is not installed");
                    failures.Add(pid);
                    continue;
                }
                try
                {
                    entries.TryGetValue(pid, out var entry);
                    Installer.Uninstall(entry, record, opts);
                    manifest.Remove(pid);
                    manifest.Save();
                    opts.Log($"OK {(record.TryGetValue("name", out var n) ? n : pid)} uninstalled.");
                }
                catch (FosswinException ex)
                {
                    Console.Error.WriteLine($"!! {pid}: {ex.Message}");
                    failures.Add(pid);
                }
            }
            return failures.Count > 0 ? 1 : 0;
        }

        public static async Task<int> CmdUpdateAsync(string[] ids, Options opts)
        {
            var entries = opts.LoadEntries();
            var manifest = Manifest.Load();
            var targets = ids != null && ids.Length > 0 ? ids : manifest.Packages.Keys.OrderBy(k => k).ToArray();
            if (targets.Length == 0)
            {
                opts.Log("nothing installed yet.");
                return 0;
            }
            var failures = new List<string>();
            foreach (var pid in targets)
            {
                var record = manifest.Get(pid);
                if (record == null)
                {
                    Console.Error.WriteLine($"!! {pid} is not installed");
                    failures.Add(pid);
                    continue;
                }
                if (!entries.TryGetValue(pid, out var entry))
                {
                    Console.Error.WriteLine($"!! {pid} is no longer in the catalog; skipping");
                    continue;
                }
                try
                {
                    var resolved = await GitHub.ResolveAsync(entry, opts.Arch);
                    var recordTag = record.TryGetValue("tag", out var t) ? (string)t : "";
                    if (resolved.Tag == (recordTag ?? ""))
                    {
                        opts.Log($"= {entry.Name} already up to date ({(resolved.Tag.Length > 0 ? resolved.Tag : "pinned")})");
                        continue;
                    }
                    opts.Log($"^ {entry.Name}: {recordTag ?? "?"} -> {resolved.Tag}");
                    var rec = await InstallOneAsync(entry, opts);
                    if (rec != null)
                    {
                        manifest.Add(pid, rec);
                        manifest.Save();
                    }
                }
                catch (FosswinException ex)
                {
                    Console.Error.WriteLine($"!! {pid}: {ex.Message}");
                    failures.Add(pid);
                }
            }
            return failures.Count > 0 ? 1 : 0;
        }

        public static int CmdList(Options opts)
        {
            var entries = opts.LoadEntries();
            foreach (var e in entries.Values.OrderBy(e => e.Category))
            {
                var replaces = e.Replaces.Count > 0 ? string.Join(", ", e.Replaces) : "-";
                opts.Log($"{e.Id,-14} {e.Name,-22} [{e.Category}] replaces: {replaces}");
            }
            opts.Log($"\n{entries.Count} packages. `fosswin info <id>` for details.");
            return 0;
        }

        public static int CmdSearch(string query, Options opts)
        {
            var entries = opts.LoadEntries();
            var q = query.ToLowerInvariant();
            var hits = entries.Values.Where(e =>
                e.Id.Contains(q) || e.Name.ToLowerInvariant().Contains(q) ||
                e.Summary.ToLowerInvariant().Contains(q) || e.Replaces.Any(r => r.ToLowerInvariant().Contains(q)))
                .OrderBy(e => e.Id).ToList();
            if (hits.Count == 0)
            {
                opts.Log($"no packages matching '{query}'");
                return 1;
            }
            foreach (var e in hits)
            {
                var replaces = e.Replaces.Count > 0 ? string.Join(", ", e.Replaces) : "-";
                opts.Log($"{e.Id,-14} {e.Name,-22} replaces: {replaces}");
                opts.Log($"               {e.Summary}");
            }
            return 0;
        }

        public static int CmdInfo(string id, Options opts)
        {
            var entries = opts.LoadEntries();
            if (!entries.TryGetValue(id, out var e))
            {
                Console.Error.WriteLine($"unknown package '{id}'");
                return 1;
            }
            opts.Log($"{e.Name}  (id: {e.Id})");
            opts.Log($"  summary:   {e.Summary}");
            opts.Log($"  replaces:  {(e.Replaces.Count > 0 ? string.Join(", ", e.Replaces) : "-")}");
            opts.Log($"  category:  {e.Category}");
            opts.Log($"  license:   {e.License}");
            opts.Log($"  homepage:  {e.Homepage}");
            if (e.SourceType == "github-release")
            {
                var repo = (string)e.Source["repo"];
                var tag = e.Source.TryGetValue("tag", out var tg) ? tg as string : null;
                opts.Log($"  source:    github.com/{repo}" + (tag != null ? $" @ {tag}" : " (latest release)"));
                foreach (var kv in e.Assets)
                    opts.Log($"    {kv.Key,-6} asset /{kv.Value.Pattern}/" + (kv.Value.Sha256 != null ? "  sha256 pinned" : ""));
                if (e.Source.TryGetValue("checksum_asset", out var ca))
                    opts.Log($"    checksum asset: {ca}");
            }
            else
            {
                opts.Log($"  source:    {e.Source["url"]}");
            }
            opts.Log($"  install:   type={e.InstallType}" + (e.SilentArgs.Length > 0 ? $" silent_args='{e.SilentArgs}'" : ""));
            if (e.Notes.Length > 0)
                opts.Log($"  notes:     {e.Notes}");
            return 0;
        }

        public static int CmdInstalled(Options opts)
        {
            var manifest = Manifest.Load();
            if (manifest.Packages.Count == 0)
            {
                opts.Log("nothing installed.");
                return 0;
            }
            foreach (var pid in manifest.Packages.Keys.OrderBy(k => k))
            {
                var r = manifest.Packages[pid];
                var name = r.TryGetValue("name", out var n) ? n : "";
                var tag = r.TryGetValue("tag", out var t) ? t : "?";
                var type = r.TryGetValue("type", out var ty) ? ty : "";
                opts.Log($"{pid,-14} {name,-22} {tag,-16} {type}");
            }
            return 0;
        }

        public static int CmdDoctor(Options opts)
        {
            opts.Log($"platform:  {Environment.OSVersion}");
            opts.Log($"data dir:  {Paths.DataDir()}");
            opts.Log($"cache dir: {Paths.CacheDir()}");
            opts.Log($"catalog:   {Paths.DefaultCatalogDir()} (+{opts.ExtraCatalogs.Count} extra)");
            try
            {
                var entries = opts.LoadEntries();
                opts.Log($"catalog entries loaded: {entries.Count}");
            }
            catch (FosswinException ex)
            {
                opts.Log($"catalog ERROR: {ex.Message}");
                return 1;
            }
            return 0;
        }
    }
}
