using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net.Http;
using System.Threading.Tasks;
using Microsoft.Win32;

namespace Fosswin.Core
{
    /// <summary>Install/uninstall of resolved, verified packages. Same semantics as the Python tool.</summary>
    public static class Installer
    {
        private static readonly HttpClient Http = new HttpClient();

        public static async Task<string> ExpectedSha256Async(ResolvedAsset resolved, bool allowUnverified)
        {
            if (resolved.PinnedSha256 != null)
                return resolved.PinnedSha256;
            if (resolved.ChecksumUrl != null)
            {
                var text = await Http.GetStringAsync(resolved.ChecksumUrl);
                var found = Checksum.ParseChecksumText(text, resolved.AssetName);
                if (found != null)
                    return found;
            }
            if (allowUnverified)
                return null;
            throw new VerificationUnavailable(
                $"no SHA-256 available for {resolved.AssetName}; use --allow-unverified to skip verification");
        }

        public static string VerifyFile(string path, ResolvedAsset resolved, bool allowUnverified)
        {
            var expected = ExpectedSha256Async(resolved, allowUnverified).GetAwaiter().GetResult();
            var actual = Checksum.Sha256File(path);
            if (expected != null && actual != expected)
                throw new ChecksumMismatch(
                    $"SHA-256 mismatch for {Path.GetFileName(path)}: expected {expected}, got {actual}");
            return actual;
        }

        public static Dictionary<string, object> Install(Entry entry, ResolvedAsset resolved,
            string downloaded, Options opts)
        {
            var itype = entry.InstallType;
            var silent = entry.SilentArgs;
            Paths.EnsureDirs();
            var record = new Dictionary<string, object>
            {
                ["name"] = entry.Name,
                ["type"] = itype,
                ["repo"] = resolved.Repo,
                ["tag"] = resolved.Tag,
                ["asset"] = resolved.AssetName,
                ["sha256"] = Checksum.Sha256File(downloaded),
                ["source_file"] = downloaded,
            };
            switch (itype)
            {
                case "msi":
                    Run(new List<string> { "msiexec", "/i", downloaded, "/qn" }
                        .Concat(silent.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries)).ToList(), opts);
                    break;
                case "exe":
                    Run(new List<string> { downloaded }
                        .Concat(silent.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries)).ToList(), opts);
                    break;
                case "zip":
                {
                    var dest = Path.Combine(Paths.AppsDir(), entry.Id);
                    if (opts.DryRun)
                        opts.Log($"  [dry-run] would extract {Path.GetFileName(downloaded)} to {dest}");
                    else
                    {
                        if (Directory.Exists(dest)) Directory.Delete(dest, true);
                        Directory.CreateDirectory(dest);
                        ZipFile.ExtractToDirectory(downloaded, dest);
                    }
                    record["path"] = dest;
                    object sub = null;
                    if (entry.Install.TryGetValue("add_to_path", out sub) && sub != null && !opts.DryRun)
                    {
                        var target = sub is bool b && b ? dest
                            : sub is string s ? Path.Combine(dest, s) : dest;
                        record["path_entry"] = target;
                        if (AddToUserPath(target))
                            opts.Log($"  added to user PATH: {target}");
                    }
                    break;
                }
                case "binary":
                {
                    var dest = Path.Combine(Paths.BinDir(), resolved.AssetName);
                    if (!opts.DryRun)
                        File.Copy(downloaded, dest, true);
                    record["path"] = dest;
                    record["path_entry"] = Paths.BinDir();
                    if (!opts.DryRun && AddToUserPath(Paths.BinDir()))
                        opts.Log($"  added to user PATH: {Paths.BinDir()}");
                    break;
                }
                case "msix":
                    Run(new List<string> { "powershell", "-NoProfile", "-Command",
                        $"Add-AppxPackage -Path '{downloaded}'" }, opts);
                    break;
                default:
                    throw new InstallError($"unknown install type '{itype}'");
            }
            return record;
        }

        public static void Uninstall(Entry entry, Dictionary<string, object> record, Options opts)
        {
            var itype = record.TryGetValue("type", out var t) ? (string)t : "exe";
            switch (itype)
            {
                case "msi":
                {
                    var msi = record.TryGetValue("source_file", out var sf) ? (string)sf : "";
                    if (opts.DryRun) { opts.Log($"  [dry-run] would run: msiexec /x {msi} /qn"); return; }
                    if (File.Exists(msi)) { Run(new List<string> { "msiexec", "/x", msi, "/qn" }, opts); return; }
                    var cmd = FindUninstallString(NameOf(entry, record));
                    if (cmd == null) throw new InstallError($"cannot uninstall {entry.Id}: cached MSI missing and no registry entry found");
                    Run(new List<string> { cmd }, opts);
                    return;
                }
                case "exe":
                {
                    var cmd = FindUninstallString(NameOf(entry, record));
                    if (cmd == null) throw new InstallError($"cannot uninstall {entry.Id}: no registry uninstall entry found");
                    var args = record.TryGetValue("uninstall_args", out var ua) ? (string)ua : entry.SilentArgs;
                    if (opts.DryRun) { opts.Log($"  [dry-run] would run: {cmd} {args}"); return; }
                    Run(new List<string> { cmd }.Concat((args ?? "/S").Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries)).ToList(), opts);
                    return;
                }
                case "zip":
                {
                    var dest = record.TryGetValue("path", out var p) ? (string)p : Path.Combine(Paths.AppsDir(), entry.Id);
                    if (opts.DryRun) opts.Log($"  [dry-run] would remove {dest}");
                    else if (Directory.Exists(dest)) Directory.Delete(dest, true);
                    if (record.TryGetValue("path_entry", out var pe))
                        RemoveFromUserPath((string)pe);
                    return;
                }
                case "binary":
                {
                    var dest = record.TryGetValue("path", out var p2) ? (string)p2 : "";
                    if (opts.DryRun) opts.Log($"  [dry-run] would remove {dest}");
                    else if (File.Exists(dest)) File.Delete(dest);
                    return;
                }
                case "msix":
                    Run(new List<string> { "powershell", "-NoProfile", "-Command",
                        $"Get-AppxPackage *{NameOf(entry, record)}* | Remove-AppxPackage" }, opts);
                    return;
                default:
                    throw new InstallError($"unknown install type '{itype}'");
            }
        }

        private static string NameOf(Entry entry, Dictionary<string, object> record) =>
            entry != null ? entry.Name : (record.TryGetValue("name", out var n) ? (string)n : "unknown");

        private static string QuoteArg(string a) =>
            a.Contains(" ") || a.Contains("\t") ? "\"" + a.Replace("\"", "\\\"") + "\"" : a;

        private static void Run(List<string> cmd, Options opts)
        {
            var printable = string.Join(" ", cmd.Select(c => c.Contains(" ") ? $"\"{c}\"" : c));
            if (opts.DryRun)
            {
                opts.Log($"  [dry-run] would run: {printable}");
                return;
            }
            if (!RuntimeInfo.IsWindows && !cmd[0].Equals("powershell", StringComparison.OrdinalIgnoreCase))
                throw new UnsupportedPlatform(
                    $"cannot execute '{cmd[0]}' on this platform; use --dry-run to preview");
            var psi = new ProcessStartInfo
            {
                FileName = cmd[0],
                WorkingDirectory = cmd.Count > 1 && File.Exists(cmd[1]) ? Path.GetDirectoryName(cmd[1]) : "",
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
            };
            psi.Arguments = string.Join(" ", cmd.Skip(1).Select(QuoteArg));
            var proc = Process.Start(psi);
            proc.WaitForExit();
            if (proc.ExitCode != 0)
            {
                var lines = (proc.StandardOutput.ReadToEnd() + proc.StandardError.ReadToEnd())
                    .Split('\n').Where(l => l.Trim().Length > 0).ToList();
                var tail = lines.Skip(Math.Max(0, lines.Count - 5));
                throw new InstallError($"command failed ({proc.ExitCode}): {printable}\n" + string.Join("\n", tail));
            }
        }

        public static string GetUserPath()
        {
            if (!RuntimeInfo.IsWindows) return "";
            using (var key = Registry.CurrentUser.OpenSubKey("Environment"))
                return key?.GetValue("Path") as string ?? "";
        }

        private static bool SetUserPath(string value)
        {
            if (!RuntimeInfo.IsWindows) return false;
            using (var key = Registry.CurrentUser.OpenSubKey("Environment", true))
            {
                key.SetValue("Path", value, RegistryValueKind.ExpandString);
                return true;
            }
        }

        public static bool AddToUserPath(string directory)
        {
            var parts = GetUserPath().Split(';').Where(p => p.Length > 0).ToList();
            if (parts.Any(p => string.Equals(p, directory, StringComparison.OrdinalIgnoreCase)))
                return true;
            parts.Add(directory);
            return SetUserPath(string.Join(";", parts));
        }

        public static bool RemoveFromUserPath(string directory)
        {
            var parts = GetUserPath().Split(';')
                .Where(p => p.Length > 0 && !string.Equals(p, directory, StringComparison.OrdinalIgnoreCase)).ToList();
            return SetUserPath(string.Join(";", parts));
        }

        public static string FindUninstallString(string displayName)
        {
            if (!RuntimeInfo.IsWindows) return null;
            var roots = new[]
            {
                (Registry.CurrentUser, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall"),
                (Registry.LocalMachine, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall"),
                (Registry.LocalMachine, @"SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall"),
            };
            var needle = displayName.ToLowerInvariant();
            foreach (var (root, sub) in roots)
            {
                using (var key = root.OpenSubKey(sub))
                {
                    if (key == null) continue;
                    foreach (var appKeyName in key.GetSubKeyNames())
                    {
                        using (var app = key.OpenSubKey(appKeyName))
                        {
                            var name = app?.GetValue("DisplayName") as string;
                            if (name != null && name.ToLowerInvariant().Contains(needle))
                                return app.GetValue("UninstallString") as string;
                        }
                    }
                }
            }
            return null;
        }
    }
}
