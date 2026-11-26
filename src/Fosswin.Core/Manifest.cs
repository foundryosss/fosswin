using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Fosswin.Core
{
    /// <summary>Record of installed packages (installed.json), same schema as the Python tool.</summary>
    public class Manifest
    {
        [JsonPropertyName("version")]
        public int Version { get; set; } = 1;

        [JsonPropertyName("packages")]
        public Dictionary<string, Dictionary<string, object>> Packages { get; set; } =
            new Dictionary<string, Dictionary<string, object>>();

        public static Manifest Load(string path = null)
        {
            path = path ?? Paths.ManifestPath();
            try
            {
                if (!File.Exists(path))
                    return new Manifest();
                using (var doc = JsonDocument.Parse(File.ReadAllText(path)))
                {
                    var m = new Manifest();
                    var root = doc.RootElement;
                    if (root.TryGetProperty("version", out var v)) m.Version = v.GetInt32();
                    if (root.TryGetProperty("packages", out var pkgs) && pkgs.ValueKind == JsonValueKind.Object)
                    {
                        foreach (var p in pkgs.EnumerateObject())
                        {
                            var rec = new Dictionary<string, object>();
                            foreach (var kv in p.Value.EnumerateObject())
                                rec[kv.Name] = kv.Value.ValueKind == JsonValueKind.String ? (object)kv.Value.GetString()
                                    : kv.Value.ValueKind == JsonValueKind.Number ? kv.Value.GetRawText()
                                    : kv.Value.GetRawText();
                            m.Packages[p.Name] = rec;
                        }
                    }
                    return m;
                }
            }
            catch (Exception) when (!File.Exists(path))
            {
                return new Manifest();
            }
            catch (JsonException)
            {
                return new Manifest();
            }
        }

        public void Save(string path = null)
        {
            path = path ?? Paths.ManifestPath();
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path)));
            var tmp = path + ".tmp";
            var opts = new JsonSerializerOptions { WriteIndented = true };
            File.WriteAllText(tmp, JsonSerializer.Serialize(this, opts));
            if (File.Exists(path)) File.Delete(path);
            File.Move(tmp, path);
        }

        public void Add(string id, Dictionary<string, object> record)
        {
            record = new Dictionary<string, object>(record);
            record["installed_at"] = DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ssZ");
            Packages[id] = record;
        }

        public void Remove(string id) => Packages.Remove(id);

        public Dictionary<string, object> Get(string id) =>
            Packages.TryGetValue(id, out var r) ? r : null;
    }
}
