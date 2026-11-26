using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Fosswin.Core;

namespace Fosswin.Core.Tests
{
    /// <summary>Dependency-free test runner (no NuGet test framework needed).</summary>
    public static class Program
    {
        private static int _passed, _failed;
        private static readonly List<string> _failures = new List<string>();

        public static int Main()
        {
            var repo = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", ".."));
            Environment.SetEnvironmentVariable("FOSSWIN_CATALOG", Path.Combine(repo, "fosswin", "catalog"));
            Run("BundledCatalog.Loads", Tests.BundledCatalogLoads);
            Run("BundledCatalog.AllHaveReplaces", Tests.BundledCatalogAllHaveReplaces);
            Run("BundledCatalog.AssetFallback", Tests.AssetFallback);
            Run("CatalogValidation.Valid", Tests.ValidEntryLoads);
            Run("CatalogValidation.BadId", () => Tests.BadIdRejected());
            Run("CatalogValidation.BadSha", () => Tests.BadShaRejected());
            Run("CatalogValidation.BadInstallType", () => Tests.BadInstallTypeRejected());
            Run("CatalogValidation.MissingDir", () => Tests.MissingDirRejected());
            Run("Checksum.ParseFormats", Tests.ParseFormats);
            Run("Checksum.Sha256File", Tests.Sha256File);
            Run("GitHub.ResolveFromRelease", Tests.ResolveFromRelease);
            Run("GitHub.ChecksumPlaceholder", Tests.ChecksumPlaceholder);
            Run("GitHub.NoMatch", () => Tests.NoMatchRaises());
            Run("Downloader.FileAndVerify", Tests.DownloadFile);
            Run("Downloader.Http", Tests.DownloadHttp);
            Run("Downloader.BadHash", () => Tests.BadHashRejected());
            Run("Manifest.Roundtrip", Tests.ManifestRoundtrip);
            Run("Install.ZipFlow", Tests.ZipInstallUninstall);
            Run("Install.DryRunNoChanges", Tests.DryRunNoChanges);
            Run("Install.ChecksumMismatchAborts", Tests.ChecksumMismatchAborts);
            Console.WriteLine();
            Console.WriteLine($"passed: {_passed}, failed: {_failed}");
            foreach (var f in _failures) Console.WriteLine("FAIL " + f);
            return _failed == 0 ? 0 : 1;
        }

        private static void Run(string name, Action test)
        {
            try { test(); _passed++; Console.WriteLine("PASS " + name); }
            catch (Exception ex) { _failed++; _failures.Add($"{name}: {ex.Message}"); Console.WriteLine("FAIL " + name + " -> " + ex.Message); }
        }
    }

    public static class Assert
    {
        public static void True(bool cond, string msg = "expected true") { if (!cond) throw new Exception(msg); }
        public static void False(bool cond, string msg = "expected false") => True(!cond, msg);
        public static void Equal(object expected, object actual, string msg = "")
        {
            if (!Equals(expected, actual))
                throw new Exception($"expected {expected ?? "null"} but got {actual ?? "null"} {msg}");
        }
        public static void Throws<T>(Action a, string contains = null) where T : Exception
        {
            try { a(); }
            catch (T ex)
            {
                if (contains != null && !ex.Message.Contains(contains))
                    throw new Exception($"exception message '{ex.Message}' does not contain '{contains}'");
                return;
            }
            throw new Exception($"expected {typeof(T).Name}");
        }
    }

    public static class Tests
    {
        private static string NewTemp()
        {
            var d = Path.Combine(Path.GetTempPath(), "fosswin-cs-test-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(d);
            Environment.SetEnvironmentVariable("FOSSWIN_HOME", d);
            return d;
        }

        private static Dictionary<string, object> BaseEntry()
        {
            return new Dictionary<string, object>();
        }

        private static string WriteCatalog(string dir, string json)
        {
            Directory.CreateDirectory(dir);
            File.WriteAllText(Path.Combine(dir, "demo.json"), json);
            return dir;
        }

        private const string ValidEntryJson = @"{
  ""id"": ""demo"", ""name"": ""Demo"", ""summary"": ""s"", ""replaces"": [""Paid""],
  ""category"": ""misc"", ""license"": ""MIT"", ""homepage"": ""https://example.com"",
  ""source"": {""type"": ""github-release"", ""repo"": ""a/b"",
               ""assets"": {""x64"": {""pattern"": ""^demo-x64\\.exe$""},
                            ""arm64"": {""pattern"": ""^demo-arm64\\.exe$""}}},
  ""install"": {""type"": ""exe""}
}";

        public static void BundledCatalogLoads()
        {
            var entries = Catalog.Load(Paths.DefaultCatalogDir());
            Assert.True(entries.Count >= 14, "expected >= 14 entries, got " + entries.Count);
            foreach (var e in entries.Values)
            {
                Assert.True(e.Assets.Count > 0 || e.SourceType == "url", e.Id + " has no assets");
                Assert.True(new[] { "msi", "exe", "zip", "binary", "msix" }.Contains(e.InstallType), e.Id + " bad install type");
            }
        }

        public static void BundledCatalogAllHaveReplaces()
        {
            foreach (var e in Catalog.Load(Paths.DefaultCatalogDir()).Values)
                Assert.True(e.Replaces.Count > 0, e.Id + " should name what it replaces");
        }

        public static void AssetFallback()
        {
            var entries = Catalog.Load(Paths.DefaultCatalogDir());
            Assert.Equal("x64", entries["git"].AssetSpecFor("arm64").Arch);
            Assert.Equal("any", entries["yt-dlp"].AssetSpecFor("arm64").Arch);
            Assert.True(entries["yt-dlp"].AssetSpecFor("x64").Matches("yt-dlp.exe"));
            Assert.False(entries["yt-dlp"].AssetSpecFor("x64").Matches("yt-dlp_win.zip"));
        }

        public static void ValidEntryLoads()
        {
            var dir = WriteCatalog(Path.Combine(NewTemp(), "cat"), ValidEntryJson);
            var entries = Catalog.Load(dir);
            Assert.True(entries.ContainsKey("demo"));
        }

        public static void BadIdRejected()
        {
            var json = ValidEntryJson.Replace("\"id\": \"demo\"", "\"id\": \"Not A Slug!\"");
            var dir = WriteCatalog(Path.Combine(NewTemp(), "cat"), json);
            Assert.Throws<CatalogError>(() => Catalog.Load(dir), "slug");
        }

        public static void BadShaRejected()
        {
            var json = ValidEntryJson.Replace("\"pattern\": \"^demo-x64",
                "\"sha256\": \"xyz\", \"pattern\": \"^demo-x64");
            var dir = WriteCatalog(Path.Combine(NewTemp(), "cat"), json);
            Assert.Throws<CatalogError>(() => Catalog.Load(dir), "64 hex");
        }

        public static void BadInstallTypeRejected()
        {
            var json = ValidEntryJson.Replace("\"type\": \"exe\"", "\"type\": \"dmg\"");
            var dir = WriteCatalog(Path.Combine(NewTemp(), "cat"), json);
            Assert.Throws<CatalogError>(() => Catalog.Load(dir), "install.type");
        }

        public static void MissingDirRejected()
        {
            Assert.Throws<CatalogError>(() => Catalog.Load("/nonexistent/dir"));
        }

        public static void ParseFormats()
        {
            var h = new string('a', 64);
            Assert.Equal(h, Checksum.ParseChecksumText($"{h}  yt-dlp.exe\n", "yt-dlp.exe"));
            Assert.Equal(h, Checksum.ParseChecksumText($"SHA256 (yt-dlp.exe) = {h}\n", "yt-dlp.exe"));
            Assert.Equal(h, Checksum.ParseChecksumText($"sha256:{h} yt-dlp.exe\n", "yt-dlp.exe"));
            Assert.Equal(h, Checksum.ParseChecksumText(
                "Name                                                    Length         Hash\n" +
                $"audacity-win-4.0.2-x86_64.msi                             123456789      {h}\n",
                "audacity-win-4.0.2-x86_64.msi"));
            Assert.Equal(null, Checksum.ParseChecksumText($"{h}  other.bin\n", "yt-dlp.exe"));
            Assert.Equal("abcd", Checksum.NormalizeExpected("SHA256:ABCD"));
        }

        public static void Sha256File()
        {
            var d = NewTemp();
            var p = Path.Combine(d, "f.bin");
            File.WriteAllBytes(p, Encoding.UTF8.GetBytes("hello fosswin"));
            Assert.Equal(Checksum.Sha256Bytes(Encoding.UTF8.GetBytes("hello fosswin")), Checksum.Sha256File(p));
        }

        private static JsonDocument FakeRelease(params string[] assets)
        {
            var arr = string.Join(",", assets.Select(a =>
                $"{{\"name\": \"{a}\", \"browser_download_url\": \"https://example.test/dl/{a}\", \"size\": 1234}}"));
            return JsonDocument.Parse($"{{\"tag_name\": \"v1.2.3\", \"assets\": [{arr}]}}");
        }

        private static Entry MakeEntry(string extraSource = "")
        {
            var json = @"{
  ""id"": ""demo"", ""name"": ""Demo"", ""summary"": ""s"", ""replaces"": [""Paid""],
  ""category"": ""misc"", ""license"": ""MIT"", ""homepage"": ""https://example.com"",
  ""source"": {""type"": ""github-release"", ""repo"": ""owner/demo"", ""tag"": null,
               ""assets"": {""x64"": {""pattern"": ""^demo-x64\\.exe$""},
                            ""arm64"": {""pattern"": ""^demo-arm64\\.exe$""}}" + extraSource + @"},
  ""install"": {""type"": ""exe""}
}";
            var dir = WriteCatalog(Path.Combine(NewTemp(), "cat"), json);
            return Catalog.Load(dir)["demo"];
        }

        public static void ResolveFromRelease()
        {
            var entry = MakeEntry(", \"checksum_asset\": \"SHA2-256SUMS\"");
            var rel = FakeRelease("demo-x64.exe", "demo-arm64.exe", "SHA2-256SUMS");
            var r = GitHub.ResolveFromRelease(entry, rel, "x64");
            Assert.Equal("demo-x64.exe", r.AssetName);
            Assert.Equal("v1.2.3", r.Tag);
            Assert.Equal("https://example.test/dl/SHA2-256SUMS", r.ChecksumUrl);
            Assert.Equal(null, r.PinnedSha256);
            var r2 = GitHub.ResolveFromRelease(entry, rel, "arm64");
            Assert.Equal("demo-arm64.exe", r2.AssetName);
        }

        public static void ChecksumPlaceholder()
        {
            var entry = MakeEntry(", \"checksum_asset\": \"{asset}.sha256\"");
            var rel = FakeRelease("demo-x64.exe", "demo-x64.exe.sha256");
            var r = GitHub.ResolveFromRelease(entry, rel, "x64");
            Assert.Equal("https://example.test/dl/demo-x64.exe.sha256", r.ChecksumUrl);
        }

        public static void NoMatchRaises()
        {
            var entry = MakeEntry();
            var rel = FakeRelease("demo-linux.tar.gz");
            Assert.Throws<ResolutionError>(() => GitHub.ResolveFromRelease(entry, rel, "x64"), "no asset matching");
        }

        public static void DownloadFile()
        {
            var d = NewTemp();
            var src = Path.Combine(d, "pkg.zip");
            File.WriteAllBytes(src, Encoding.UTF8.GetBytes("payload-payload"));
            var dest = Path.Combine(d, "out", "pkg.zip");
            var expected = Checksum.Sha256Bytes(File.ReadAllBytes(src));
            Downloader.DownloadAsync("file://" + src, dest, expected).Wait();
            Assert.True(File.Exists(dest));
            Assert.Equal("payload-payload", Encoding.UTF8.GetString(File.ReadAllBytes(dest)));
        }

        public static void DownloadHttp()
        {
            var d = NewTemp();
            var payload = Encoding.UTF8.GetBytes("http payload " + new string('x', 5000));
            File.WriteAllBytes(Path.Combine(d, "pkg.bin"), payload);
            var listener = new HttpListener();
            listener.Prefixes.Add("http://127.0.0.1:0/"); // invalid; replaced below
            listener.Stop();
            listener = new HttpListener();
            var port = GetFreePort();
            listener.Prefixes.Add($"http://127.0.0.1:{port}/");
            listener.Start();
            var cts = new CancellationTokenSource();
            var server = Task.Run(() =>
            {
                var ctx = listener.GetContext();
                ctx.Response.ContentType = "application/octet-stream";
                ctx.Response.ContentLength64 = payload.Length;
                ctx.Response.OutputStream.Write(payload, 0, payload.Length);
                ctx.Response.Close();
            });
            try
            {
                var dest = Path.Combine(d, "out", "pkg.bin");
                Downloader.DownloadAsync($"http://127.0.0.1:{port}/pkg.bin", dest,
                    Checksum.Sha256Bytes(payload)).Wait();
                Assert.True(new FileInfo(dest).Length == payload.Length,
                    $"expected {payload.Length} bytes, got {new FileInfo(dest).Length}");
            }
            finally
            {
                cts.Cancel();
                listener.Stop();
                server.Wait(2000);
            }
        }

        private static int GetFreePort()
        {
            var l = new System.Net.Sockets.TcpListener(IPAddress.Loopback, 0);
            l.Start();
            var port = ((IPEndPoint)l.LocalEndpoint).Port;
            l.Stop();
            return port;
        }

        public static void BadHashRejected()
        {
            var d = NewTemp();
            var src = Path.Combine(d, "pkg.bin");
            File.WriteAllBytes(src, new byte[] { 1, 2, 3 });
            var dest = Path.Combine(d, "out", "pkg.bin");
            Assert.Throws<ChecksumMismatch>(() =>
                Downloader.DownloadAsync("file://" + src, dest, new string('0', 64)).GetAwaiter().GetResult());
            Assert.False(File.Exists(dest));
        }

        public static void ManifestRoundtrip()
        {
            var d = NewTemp();
            var path = Path.Combine(d, "installed.json");
            var m = Manifest.Load(path);
            Assert.Equal(0, m.Packages.Count);
            m.Add("7zip", new Dictionary<string, object> { ["name"] = "7-Zip", ["tag"] = "26.06" });
            m.Add("yt-dlp", new Dictionary<string, object> { ["name"] = "yt-dlp" });
            m.Save(path);
            var m2 = Manifest.Load(path);
            Assert.Equal(2, m2.Packages.Count);
            Assert.Equal("26.06", m2.Packages["7zip"]["tag"]);
            Assert.True(m2.Packages["7zip"].ContainsKey("installed_at"));
            m2.Remove("7zip");
            m2.Save(path);
            Assert.Equal(1, Manifest.Load(path).Packages.Count);
        }

        private static string MakeZip(string path)
        {
            using (var zip = ZipFile.Open(path, ZipArchiveMode.Create))
            {
                var e = zip.CreateEntry("pkg/readme.txt");
                using (var w = new StreamWriter(e.Open())) w.Write("hi");
            }
            return path;
        }

        private static string DemoCatalog(string assetPath)
        {
            var json = @"{
  ""id"": ""demozip"", ""name"": ""DemoZip"", ""summary"": ""test"", ""replaces"": [""PaidTool""],
  ""category"": ""misc"", ""license"": ""MIT"", ""homepage"": ""https://example.com"",
  ""source"": {""type"": ""url"", ""url"": ""file://" + assetPath.Replace("\\", "/") + @""",
               ""sha256"": """ + Checksum.Sha256File(assetPath) + @"""},
  ""install"": {""type"": ""zip""}
}";
            return WriteCatalog(Path.Combine(NewTemp(), "cat"), json);
        }

        private static Options StoreOpts(string catdir) =>
            new Options { Yes = true, QuietProgress = true, ExtraCatalogs = { catdir } };

        public static void ZipInstallUninstall()
        {
            var asset = MakeZip(Path.Combine(NewTemp(), "demo.zip"));
            var catdir = DemoCatalog(asset);
            var opts = StoreOpts(catdir);
            var entry = opts.LoadEntries()["demozip"];
            var resolved = GitHub.ResolveAsync(entry, "x64").GetAwaiter().GetResult();
            var dest = Path.Combine(Paths.CacheDir(), resolved.AssetName);
            Downloader.DownloadAsync(resolved.DownloadUrl, dest, resolved.PinnedSha256).Wait();
            var record = Installer.Install(entry, resolved, dest, opts);
            var m = Manifest.Load();
            m.Add("demozip", record);
            m.Save();
            Assert.True(Directory.Exists(Path.Combine(Paths.AppsDir(), "demozip", "pkg")));
            Assert.True(File.Exists(Path.Combine(Paths.AppsDir(), "demozip", "pkg", "readme.txt")));
            Assert.True(Manifest.Load().Get("demozip") != null, "manifest should contain demozip");
            Installer.Uninstall(entry, Manifest.Load().Get("demozip"), opts);
            Assert.False(Directory.Exists(Path.Combine(Paths.AppsDir(), "demozip")));
        }

        public static void DryRunNoChanges()
        {
            var asset = MakeZip(Path.Combine(NewTemp(), "demo.zip"));
            var catdir = DemoCatalog(asset);
            var opts = StoreOpts(catdir);
            opts.DryRun = true;
            var entry = opts.LoadEntries()["demozip"];
            var resolved = GitHub.ResolveAsync(entry, "x64").GetAwaiter().GetResult();
            var dest = Path.Combine(Paths.CacheDir(), resolved.AssetName);
            Downloader.DownloadAsync(resolved.DownloadUrl, dest, resolved.PinnedSha256).Wait();
            var record = Installer.Install(entry, resolved, dest, opts);
            Assert.True(record != null);
            Assert.False(Directory.Exists(Path.Combine(Paths.AppsDir(), "demozip")));
            Assert.Equal(0, Manifest.Load().Packages.Count);
        }

        public static void ChecksumMismatchAborts()
        {
            var asset = MakeZip(Path.Combine(NewTemp(), "demo.zip"));
            var json = @"{
  ""id"": ""demozip"", ""name"": ""DemoZip"", ""summary"": ""t"", ""replaces"": [""P""],
  ""category"": ""misc"", ""license"": ""MIT"", ""homepage"": ""https://example.com"",
  ""source"": {""type"": ""url"", ""url"": ""file://" + asset.Replace("\\", "/") + @""",
               ""sha256"": """ + new string('0', 64) + @"""},
  ""install"": {""type"": ""zip""}
}";
            var catdir = WriteCatalog(Path.Combine(NewTemp(), "cat"), json);
            var opts = StoreOpts(catdir);
            var entry = opts.LoadEntries()["demozip"];
            var resolved = GitHub.ResolveAsync(entry, "x64").GetAwaiter().GetResult();
            var dest = Path.Combine(Paths.CacheDir(), resolved.AssetName);
            Assert.Throws<ChecksumMismatch>(() =>
                Downloader.DownloadAsync(resolved.DownloadUrl, dest, resolved.PinnedSha256).GetAwaiter().GetResult());
        }
    }
}
