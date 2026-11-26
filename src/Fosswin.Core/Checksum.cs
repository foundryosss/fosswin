using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace Fosswin.Core
{
    public static class Checksum
    {
        private static readonly Regex Hex64 = new Regex("[0-9a-fA-F]{64}", RegexOptions.Compiled);

        public static string Sha256File(string path)
        {
            using (var sha = SHA256.Create())
            using (var fs = File.OpenRead(path))
                return ToHex(sha.ComputeHash(fs));
        }

        public static string Sha256Bytes(byte[] data)
        {
            using (var sha = SHA256.Create())
                return ToHex(sha.ComputeHash(data));
        }

        public static string ToHex(byte[] hash)
        {
            var sb = new StringBuilder(hash.Length * 2);
            foreach (var b in hash)
                sb.Append(b.ToString("x2"));
            return sb.ToString();
        }

        /// <summary>
        /// Tolerant parser for common checksum-file formats:
        /// "hex  name", "hex *name", "sha256:hex name", BSD "SHA256 (name) = hex",
        /// and column tables ("Name Length Hash"). Returns lowercase hex or null.
        /// </summary>
        public static string ParseChecksumText(string text, string assetName)
        {
            foreach (var line in text.Replace("\r\n", "\n").Split('\n'))
            {
                if (!line.Contains(assetName))
                    continue;
                var m = Hex64.Match(line);
                if (m.Success)
                    return m.Value.ToLowerInvariant();
            }
            return null;
        }

        public static string NormalizeExpected(string value)
        {
            var v = (value ?? "").Trim().ToLowerInvariant();
            return v.StartsWith("sha256:") ? v.Substring(7) : v;
        }
    }
}
