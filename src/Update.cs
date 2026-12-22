// MagicBridge - finds and fetches a newer version from the project's GitHub releases.
using System;
using System.IO;
using System.Net;
using System.Security.Cryptography;

namespace MagicBridge
{
    // The release file "version.txt": the version in the first line, then one
    // "<sha256> <file name>" line per file.
    public class Release
    {
        public const string Url =
            "https://github.com/shluboto/MagicBridge/releases/latest/download/";
        public readonly string Version;
        readonly string[] lines;

        Release(string[] l)
        {
            lines = l;
            Version = l[0].Trim();
        }

        public static Release Parse(string text)
        {
            string[] l = text.Replace("\r", "").Split('\n');
            Version v;
            if (!System.Version.TryParse(l[0].Trim(), out v))
                throw new InvalidDataException("the version file can't be read");
            return new Release(l);
        }

        public bool NewerThan(string version)
        {
            return new Version(Version) > new Version(version);
        }

        public string HashOf(string file)
        {
            foreach (string s in lines)
            {
                string[] p = s.Split(
                    new char[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
                if (p.Length == 2 && p[1] == file) return p[0].ToLowerInvariant();
            }
            throw new InvalidDataException(file + " is missing in this release");
        }

        // get(address) returns the content of a file on the web. Throws when the file
        // isn't the one the release names.
        public byte[] Fetch(string file, Func<string, byte[]> get)
        {
            byte[] b = get(Url.Replace("latest/download", "download/v" + Version) + file);
            string h;
            using (SHA256 s = new SHA256Managed())
                h = BitConverter.ToString(s.ComputeHash(b))
                    .Replace("-", "")
                    .ToLowerInvariant();
            if (h != HashOf(file)) throw new InvalidDataException("the download is damaged");
            return b;
        }

        public static byte[] Download(string url)
        {
            ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12;
            using (WebClient w = new WebClient()) return w.DownloadData(url);
        }
    }
}
