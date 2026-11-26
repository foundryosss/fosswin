using System;
using System.IO;

namespace Fosswin.Core
{
    public static class Paths
    {
        public const string AppName = "fosswin";

        public static string DataDir()
        {
            var overrideDir = Environment.GetEnvironmentVariable("FOSSWIN_HOME");
            if (!string.IsNullOrEmpty(overrideDir))
                return Path.GetFullPath(Environment.ExpandEnvironmentVariables(overrideDir));
            if (RuntimeInfo.IsWindows)
            {
                var local = Environment.GetEnvironmentVariable("LOCALAPPDATA");
                if (string.IsNullOrEmpty(local))
                    local = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "AppData", "Local");
                return Path.Combine(local, AppName);
            }
            var xdg = Environment.GetEnvironmentVariable("XDG_DATA_HOME");
            if (string.IsNullOrEmpty(xdg))
                xdg = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".local", "share");
            return Path.Combine(xdg, AppName);
        }

        public static string CacheDir() => Path.Combine(DataDir(), "cache");
        public static string AppsDir() => Path.Combine(DataDir(), "apps");
        public static string BinDir() => Path.Combine(DataDir(), "bin");
        public static string ManifestPath() => Path.Combine(DataDir(), "installed.json");

        public static string DefaultCatalogDir()
        {
            var env = Environment.GetEnvironmentVariable("FOSSWIN_CATALOG");
            if (!string.IsNullOrEmpty(env) && Directory.Exists(env))
                return env;
            var packaged = Path.Combine(AppContext.BaseDirectory, "catalog");
            if (Directory.Exists(packaged))
                return packaged;
            var baseDir = AppContext.BaseDirectory;
            for (var dir = new DirectoryInfo(baseDir); dir != null; dir = dir.Parent)
            {
                var candidate = Path.Combine(dir.FullName, "fosswin", "catalog");
                if (Directory.Exists(candidate))
                    return candidate;
            }
            return packaged;
        }

        public static void EnsureDirs()
        {
            Directory.CreateDirectory(DataDir());
            Directory.CreateDirectory(CacheDir());
            Directory.CreateDirectory(AppsDir());
            Directory.CreateDirectory(BinDir());
        }
    }

    internal static class RuntimeInfo
    {
        public static bool IsWindows => Environment.OSVersion.Platform == PlatformID.Win32NT;
    }
}
