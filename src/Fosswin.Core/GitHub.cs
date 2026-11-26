using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

namespace Fosswin.Core
{
    public class ResolvedAsset
    {
        public string AssetName;
        public string DownloadUrl;
        public long Size;
        public string Tag;
        public string Repo;
        public string PinnedSha256;
        public string ChecksumUrl;
    }

    public static class GitHub
    {
        private const string Api = "https://api.github.com";
        private const string UA = "fosswin/1.0 (+https://github.com/foundryosss/fosswin)";

        private static readonly HttpClient Http = CreateClient(null);

        private static HttpClient CreateClient(string token)
        {
            var client = new HttpClient();
            client.DefaultRequestHeaders.Add("User-Agent", UA);
            client.DefaultRequestHeaders.Add("Accept", "application/vnd.github+json");
            if (!string.IsNullOrEmpty(token))
                client.DefaultRequestHeaders.Authorization =
                    new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", token);
            client.Timeout = TimeSpan.FromSeconds(30);
            return client;
        }

        public static async Task<JsonDocument> GetReleaseAsync(string repo, string tag)
        {
            var url = tag == null
                ? $"{Api}/repos/{repo}/releases/latest"
                : $"{Api}/repos/{repo}/releases/tags/{tag}";
            var token = Environment.GetEnvironmentVariable("GITHUB_TOKEN");
            try
            {
                return await GetJsonAsync(url, token);
            }
            catch (ResolutionError) when (!string.IsNullOrEmpty(token))
            {
                // invalid token: retry unauthenticated
                return await GetJsonAsync(url, null);
            }
        }

        private static async Task<JsonDocument> GetJsonAsync(string url, string token)
        {
            HttpResponseMessage resp;
            var client = string.IsNullOrEmpty(token) ? Http : CreateClient(token);
            try
            {
                resp = await client.GetAsync(url);
            }
            catch (HttpRequestException ex)
            {
                throw new ResolutionError($"cannot reach GitHub API: {ex.Message}");
            }
            if (resp.StatusCode == HttpStatusCode.Unauthorized && !string.IsNullOrEmpty(token))
                throw new ResolutionError("unauthorized"); // triggers the unauthenticated retry above
            if (resp.StatusCode == HttpStatusCode.NotFound)
                throw new ResolutionError($"not found on GitHub: {url}");
            if ((int)resp.StatusCode == 403 || (int)resp.StatusCode == 429)
            {
                var remaining = resp.Headers.Contains("X-RateLimit-Remaining")
                    ? resp.Headers.GetValues("X-RateLimit-Remaining").First() : null;
                if (remaining == "0")
                {
                    var reset = resp.Headers.Contains("X-RateLimit-Reset")
                        ? resp.Headers.GetValues("X-RateLimit-Reset").First() : "?";
                    throw new ResolutionError(
                        $"GitHub API rate limit exceeded for {url} (resets at unix {reset}); set a valid GITHUB_TOKEN");
                }
                var hint = !string.IsNullOrEmpty(token)
                    ? " (invalid GITHUB_TOKEN? unset it or replace it with a valid one)" : "";
                throw new ResolutionError($"GitHub API error {(int)resp.StatusCode} for {url}{hint}");
            }
            if (!resp.IsSuccessStatusCode)
                throw new ResolutionError($"GitHub API error {(int)resp.StatusCode} for {url}");
            var text = await resp.Content.ReadAsStringAsync();
            return JsonDocument.Parse(text);
        }

        /// <summary>Offline-testable asset selection against a parsed release document.</summary>
        public static ResolvedAsset ResolveFromRelease(Entry entry, JsonDocument release, string arch)
        {
            var src = entry.Source;
            var repo = (string)src["repo"];
            var tagProp = src.ContainsKey("tag") ? src["tag"] as string : null;
            var tag = release.RootElement.GetProperty("tag_name").GetString();
            var assets = release.RootElement.GetProperty("assets").EnumerateArray().ToList();
            var spec = entry.AssetSpecFor(arch);
            var asset = assets
                .Select(a => a.GetProperty("name").GetString())
                .Where(n => spec.Matches(n))
                .OrderBy(n => n)
                .FirstOrDefault();
            if (asset == null)
            {
                var available = string.Join(", ", assets.Select(a => a.GetProperty("name").GetString()).Take(10));
                throw new ResolutionError(
                    $"no asset matching /{spec.Pattern}/ in {repo}@{tag}. Available: {available}");
            }
            var assetEl = assets.First(a => a.GetProperty("name").GetString() == asset);
            string checksumUrl = null;
            if (src.TryGetValue("checksum_asset", out var ca) && ca is string caStr)
            {
                var pattern = caStr.Replace("{asset}", Regex.Escape(asset));
                var sums = assets
                    .Select(a => a.GetProperty("name").GetString())
                    .Where(n => Regex.IsMatch(n, pattern, RegexOptions.IgnoreCase) || n == caStr)
                    .OrderBy(n => n)
                    .FirstOrDefault();
                if (sums != null)
                {
                    var sumsEl = assets.First(a => a.GetProperty("name").GetString() == sums);
                    checksumUrl = sumsEl.GetProperty("browser_download_url").GetString();
                }
            }
            return new ResolvedAsset
            {
                AssetName = asset,
                DownloadUrl = assetEl.GetProperty("browser_download_url").GetString(),
                Size = assetEl.TryGetProperty("size", out var sz) ? sz.GetInt64() : 0,
                Tag = tag,
                Repo = repo,
                PinnedSha256 = spec.Sha256,
                ChecksumUrl = checksumUrl,
            };
        }

        public static async Task<ResolvedAsset> ResolveAsync(Entry entry, string arch)
        {
            var src = entry.Source;
            if (entry.SourceType == "url")
            {
                var url = ((string)src["url"]).Replace("{arch}", arch);
                return new ResolvedAsset
                {
                    AssetName = url.Substring(url.LastIndexOf('/') + 1),
                    DownloadUrl = url,
                    Size = 0,
                    Tag = src.ContainsKey("tag") ? src["tag"] as string : "",
                    Repo = "",
                    PinnedSha256 = src.TryGetValue("sha256", out var s) ? s as string : null,
                    ChecksumUrl = src.TryGetValue("sha256_url", out var su) ? su as string : null,
                };
            }
            var repo = (string)src["repo"];
            var tag = src.ContainsKey("tag") ? src["tag"] as string : null;
            var release = await GetReleaseAsync(repo, tag);
            return ResolveFromRelease(entry, release, arch);
        }
    }
}
