using System;
using System.IO;
using System.Net.Http;
using System.Security.Cryptography;
using System.Threading.Tasks;

namespace Fosswin.Core
{
    public static class Downloader
    {
        private static readonly HttpClient Http = new HttpClient();

        static Downloader()
        {
            Http.DefaultRequestHeaders.Add("User-Agent", "fosswin/1.0");
            Http.Timeout = TimeSpan.FromMinutes(30);
        }

        /// <summary>
        /// Downloads url (http/https, file:// or plain path) to dest, streaming SHA-256.
        /// If expectedSha256 is given the file is verified and removed on mismatch.
        /// </summary>
        public static async Task DownloadAsync(string url, string dest, string expectedSha256 = null,
            IProgress<string> progress = null)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(dest)));
            var tmp = dest + ".part";
            string actual;
            try
            {
                using (var sha = SHA256.Create())
                {
                    Stream input;
                    long total = 0;
                    if (url.StartsWith("file://"))
                    {
                        input = File.OpenRead(url.Substring(7));
                        total = new FileInfo(url.Substring(7)).Length;
                    }
                    else if (File.Exists(url))
                    {
                        input = File.OpenRead(url);
                        total = new FileInfo(url).Length;
                    }
                    else
                    {
                        var resp = await Http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead);
                        if (!resp.IsSuccessStatusCode)
                            throw new DownloadError($"failed to download {url}: HTTP {(int)resp.StatusCode}");
                        total = resp.Content.Headers.ContentLength ?? 0;
                        input = await resp.Content.ReadAsStreamAsync();
                    }
                    using (input)
                    using (var output = File.Create(tmp))
                    {
                        var buffer = new byte[1 << 20];
                        long done = 0;
                        int read;
                        while ((read = await input.ReadAsync(buffer, 0, buffer.Length)) > 0)
                        {
                            await output.WriteAsync(buffer, 0, read);
                            sha.TransformBlock(buffer, 0, read, null, 0);
                            done += read;
                            if (progress != null && done % (5L << 20) == 0)
                                progress.Report($"  {Path.GetFileName(dest)}: {done / (1 << 20)} MiB");
                        }
                        sha.TransformFinalBlock(buffer, 0, 0);
                        actual = Checksum.ToHex(sha.Hash);
                    }
                }
            }
            catch (Exception ex) when (!(ex is FosswinException))
            {
                TryDelete(tmp);
                throw new DownloadError($"failed to download {url}: {ex.Message}");
            }
            if (expectedSha256 != null)
            {
                var expected = Checksum.NormalizeExpected(expectedSha256);
                if (actual != expected)
                {
                    TryDelete(tmp);
                    throw new ChecksumMismatch(
                        $"SHA-256 mismatch for {Path.GetFileName(dest)}: expected {expected}, got {actual}");
                }
            }
            if (File.Exists(dest)) File.Delete(dest);
            File.Move(tmp, dest);
        }

        private static void TryDelete(string path)
        {
            try { if (File.Exists(path)) File.Delete(path); } catch { }
        }
    }
}
