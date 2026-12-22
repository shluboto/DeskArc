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

        Release(string[] lines)
        {
            this.lines = lines;
            Version = lines[0].Trim();
        }

        public static Release Parse(string text)
        {
            string[] lines = text.Replace("\r", "").Split('\n');
            Version parsed;
            if (!System.Version.TryParse(lines[0].Trim(), out parsed))
                throw new InvalidDataException("the version file can't be read");

            return new Release(lines);
        }

        public bool NewerThan(string version)
        {
            return new Version(Version) > new Version(version);
        }

        public string HashOf(string file)
        {
            foreach (string line in lines)
            {
                string[] parts = line.Split(
                    new char[] { ' ' },
                    StringSplitOptions.RemoveEmptyEntries);
                if (parts.Length == 2 && parts[1] == file) return parts[0].ToLowerInvariant();
            }

            throw new InvalidDataException(file + " is missing in this release");
        }

        // get(address) returns the content of a file on the web. Throws when the file
        // isn't the one the release names.
        public byte[] Fetch(string file, Func<string, byte[]> get)
        {
            string folder = Url.Replace("latest/download", "download/v" + Version);
            byte[] data = get(folder + file);
            string hash;
            using (SHA256 sha = new SHA256Managed())
                hash = BitConverter.ToString(sha.ComputeHash(data))
                    .Replace("-", "")
                    .ToLowerInvariant();
            if (hash != HashOf(file))
                throw new InvalidDataException("the download is damaged");

            return data;
        }

        public static byte[] Download(string url)
        {
            ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12;
            using (WebClient client = new WebClient()) return client.DownloadData(url);
        }
    }
}
