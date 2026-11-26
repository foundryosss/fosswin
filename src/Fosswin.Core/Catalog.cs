using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Fosswin.Core
{
    public class AssetSpec
    {
        public string Arch;
        public string Pattern;
        public string Sha256;
        public Regex Rx;

        public bool Matches(string name) => Rx.IsMatch(name);
    }

    public class Entry
    {
        public string Id;
        public string Name;
        public string Summary;
        public List<string> Replaces = new List<string>();
        public string Category;
        public string License;
        public string Homepage;
        public Dictionary<string, object> Source;
        public Dictionary<string, object> Install;
        public string Notes = "";
        public string FilePath;
        public Dictionary<string, AssetSpec> Assets = new Dictionary<string, AssetSpec>();

        private static readonly string[] ArchFallback = { "x64", "any" };

        public string SourceType => Source != null && Source.ContainsKey("type") ? (string)Source["type"] : null;
        public string InstallType => Install != null && Install.ContainsKey("type") ? (string)Install["type"] : "exe";
        public string SilentArgs => Install != null && Install.ContainsKey("silent_args") ? (string)Install["silent_args"] : "";

        public AssetSpec AssetSpecFor(string arch)
        {
            foreach (var key in new[] { arch }.Concat(ArchFallback))
                if (Assets.ContainsKey(key))
                    return Assets[key];
            if (Assets.Count > 0)
                return Assets.First().Value;
            throw new CatalogError($"entry '{Id}' defines no assets");
        }
    }

    public static class Catalog
    {
        private static readonly HashSet<string> InstallTypes =
            new HashSet<string> { "msi", "exe", "zip", "binary", "msix" };
        private static readonly HashSet<string> SourceTypes =
            new HashSet<string> { "github-release", "url" };
        private static readonly HashSet<string> ArchKeys =
            new HashSet<string> { "x64", "arm64", "x86", "any" };

        public static Dictionary<string, Entry> Load(params string[] dirs)
        {
            var entries = new Dictionary<string, Entry>();
            foreach (var dir in dirs)
            {
                if (!Directory.Exists(dir))
                    throw new CatalogError($"catalog directory not found: {dir}");
                foreach (var file in Directory.GetFiles(dir, "*.json").OrderBy(f => f))
                {
                    var data = JsonDocument.Parse(File.ReadAllText(file)).RootElement;
                    entries[Validate(data, file).Id] = EntryFrom(data, file);
                }
            }
            return entries;
        }

        public static Entry Validate(JsonElement data, string where)
        {
            Require(data.ValueKind == JsonValueKind.Object, "entry must be a JSON object", where);
            foreach (var key in new[] { "id", "name", "summary", "category", "license", "homepage", "source", "install" })
                Require(data.TryGetProperty(key, out _), $"missing required key '{key}'", where);
            var id = data.GetProperty("id").GetString();
            Require(Regex.IsMatch(id ?? "", "^[a-z0-9][a-z0-9-]*$"), "id must be a lowercase slug", where);
            var replaces = data.GetProperty("replaces");
            Require(replaces.ValueKind == JsonValueKind.Array, "replaces must be a list", where);
            var src = data.GetProperty("source");
            Require(src.ValueKind == JsonValueKind.Object, "source must be an object", where);
            var stype = src.GetProperty("type").GetString();
            Require(SourceTypes.Contains(stype), "source.type must be one of " + string.Join(", ", SourceTypes), where);
            if (stype == "github-release")
            {
                var repo = src.GetProperty("repo").GetString();
                Require(Regex.IsMatch(repo ?? "", @"^[\w.-]+/[\w.-]+$"), "source.repo must look like 'owner/name'", where);
                Require(src.TryGetProperty("assets", out var assets) && assets.ValueKind == JsonValueKind.Object && assets.EnumerateObject().Any(),
                    "github-release source needs a non-empty 'assets' map", where);
                foreach (var archProp in assets.EnumerateObject())
                {
                    Require(ArchKeys.Contains(archProp.Name), $"unknown arch key '{archProp.Name}'", where);
                    var spec = archProp.Value;
                    Require(spec.TryGetProperty("pattern", out var pat) && pat.ValueKind == JsonValueKind.String,
                        $"assets.{archProp.Name} needs a 'pattern'", where);
                    if (spec.TryGetProperty("sha256", out var sha))
                        Require(Regex.IsMatch(sha.GetString() ?? "", "^[0-9a-fA-F]{64}$"),
                            $"assets.{archProp.Name}.sha256 must be 64 hex chars", where);
                }
            }
            else
            {
                var url = src.GetProperty("url").GetString();
                Require(url != null && (url.StartsWith("http://") || url.StartsWith("https://") || url.StartsWith("file://")),
                    "url source needs a 'url'", where);
            }
            var inst = data.GetProperty("install");
            Require(inst.ValueKind == JsonValueKind.Object, "install must be an object", where);
            var itype = inst.GetProperty("type").GetString();
            Require(InstallTypes.Contains(itype), "install.type must be one of " + string.Join(", ", InstallTypes), where);
            return EntryFrom(data, where);
        }

        private static Entry EntryFrom(JsonElement data, string path)
        {
            var e = new Entry
            {
                Id = data.GetProperty("id").GetString(),
                Name = data.GetProperty("name").GetString(),
                Summary = data.GetProperty("summary").GetString(),
                Category = data.GetProperty("category").GetString(),
                License = data.GetProperty("license").GetString(),
                Homepage = data.GetProperty("homepage").GetString(),
                Source = ToDict(data.GetProperty("source")),
                Install = ToDict(data.GetProperty("install")),
                FilePath = path,
            };
            if (data.TryGetProperty("replaces", out var rep))
                e.Replaces = rep.EnumerateArray().Select(x => x.GetString()).ToList();
            if (data.TryGetProperty("notes", out var n))
                e.Notes = n.GetString() ?? "";
            if (e.SourceType == "github-release")
            {
                foreach (var archProp in data.GetProperty("source").GetProperty("assets").EnumerateObject())
                {
                    var spec = archProp.Value;
                    var pattern = spec.GetProperty("pattern").GetString();
                    e.Assets[archProp.Name] = new AssetSpec
                    {
                        Arch = archProp.Name,
                        Pattern = pattern,
                        Sha256 = spec.TryGetProperty("sha256", out var s) ? s.GetString() : null,
                        Rx = new Regex(pattern, RegexOptions.IgnoreCase),
                    };
                }
            }
            return e;
        }

        private static Dictionary<string, object> ToDict(JsonElement obj)
        {
            var d = new Dictionary<string, object>();
            foreach (var p in obj.EnumerateObject())
                d[p.Name] = p.Value.ValueKind == JsonValueKind.String ? (object)p.Value.GetString()
                    : p.Value.ValueKind == JsonValueKind.Null ? null
                    : p.Value.GetRawText();
            return d;
        }

        private static void Require(bool cond, string msg, string where)
        {
            if (!cond)
                throw new CatalogError($"{where}: {msg}");
        }
    }
}
