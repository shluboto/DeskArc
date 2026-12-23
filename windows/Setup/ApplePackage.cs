// MagicBridge Setup - Apple's driver package for the Magic Mouse: three files, fetched from
// Apple's own server or taken from a copy, and installed as Windows installs any driver. With
// it Windows sets the scroll filter itself whenever the mouse is paired.
// Apple only offers the files inside its Boot Camp download of 700 MB. They lie in one piece
// near its start, so the download ends there, after 95 MB. Their hashes are fixed: if Apple
// ever changes the download, nothing is installed.
using System;
using System.ComponentModel;
using System.IO;
using System.IO.Compression;
using System.Net;
using System.Runtime.InteropServices;
using System.Security.Cryptography;

static class ApplePackage
{
    public const string Licence = "https://support.apple.com/kb/HT3981";
    const string Url = "https://swcdn.apple.com/content/downloads/48/55/002-34411-A_GQNVCB6UOC/m67xlo3dipbdxmdeeocd39hmxka5o9dg2k/BootCampESD.pkg";
    // where the packed disk image starts in the download
    const int ImageAt = 5251;
    // the compressed piece of the unpacked image that holds the files
    const int PieceAt = 94742770;
    const int PieceSize = 324084;
    public const int Megabytes = 95;

    class Part
    {
        public string Name;
        public int At; // in the piece, once that is unpacked
        public int Size;
        public string Sha256;
    }

    static readonly Part Inf = new Part
    {
        Name = "AppleWirelessMouse.inf",
        At = 743424,
        Size = 4232,
        Sha256 = "7B17ED0622A30C615F046C8E256A0D5651AF08EE6E404323C07BD84FF35552FC"
    };

    static readonly Part Catalog = new Part
    {
        Name = "AppleWirelessMouse.cat",
        At = 829440,
        Size = 10814,
        Sha256 = "D2D81F1A2800299EF57975C0C5859286B6E1699972F88ACDA1E68E3806EE044A"
    };

    static readonly Part Driver = new Part
    {
        Name = ScrollDriver.FileName,
        At = 749568,
        Size = 78424,
        Sha256 = "08F33D7E3ECE2C73950A9706F1C4C9057894EAEAF1C4FB355F261F3C2333378F"
    };

    static readonly Part[] All = { Driver, Inf, Catalog };

    // ---- getting the files ----

    // Fetches the files into the folder. progress gets the megabytes done so far.
    public static void Download(string folder, Action<int> progress)
    {
        ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12;
        HttpWebRequest request = (HttpWebRequest)WebRequest.Create(Url);
        request.AddRange(ImageAt);
        byte[] piece;
        try
        {
            using (HttpWebResponse response = (HttpWebResponse)request.GetResponse())
            {
                if (response.StatusCode != HttpStatusCode.PartialContent)
                    throw new IOException("Apple's server didn't send the part asked for");

                using (Stream packed = response.GetResponseStream())
                using (Stream image = new GZipStream(packed, CompressionMode.Decompress))
                {
                    piece = ReadPiece(image, progress);
                    request.Abort(); // closing would read the other 600 MB first
                }
            }
        }
        catch (InvalidDataException)
        {
            throw new IOException("Apple's download has changed");
        }

        foreach (Part part in All)
        {
            byte[] data = new byte[part.Size];
            Buffer.BlockCopy(piece, part.At, data, 0, part.Size);
            if (!IsGenuine(part, data)) throw new IOException("Apple's download has changed");

            File.WriteAllBytes(Path.Combine(folder, part.Name), data);
        }
    }

    // Skips to the piece and unpacks it.
    static byte[] ReadPiece(Stream image, Action<int> progress)
    {
        byte[] buffer = new byte[1 << 16];
        int position = 0;
        int told = -1;
        while (position < PieceAt)
        {
            int read = image.Read(buffer, 0, Math.Min(buffer.Length, PieceAt - position));
            if (read == 0) throw new EndOfStreamException();

            position += read;
            if (position / 1000000 == told) continue;

            told = position / 1000000;
            progress(told);
        }

        byte[] piece = new byte[PieceSize];
        for (int filled = 0; filled < PieceSize;)
        {
            int read = image.Read(piece, filled, PieceSize - filled);
            if (read == 0) throw new EndOfStreamException();

            filled += read;
        }

        // zlib: two bytes, then what DeflateStream reads
        using (MemoryStream packed = new MemoryStream(piece, 2, PieceSize - 2))
        using (DeflateStream unpack = new DeflateStream(packed, CompressionMode.Decompress))
        using (MemoryStream data = new MemoryStream())
        {
            unpack.CopyTo(data);

            return data.ToArray();
        }
    }

    // Copies the driver file, and the package's other two files when they lie next to it.
    public static void CopyFrom(string driver, string folder)
    {
        File.Copy(driver, Path.Combine(folder, Driver.Name), true);
        foreach (Part part in new Part[] { Inf, Catalog })
        {
            string file = Path.Combine(Path.GetDirectoryName(driver), part.Name);
            if (File.Exists(file)) File.Copy(file, Path.Combine(folder, part.Name), true);
        }
    }

    // ---- checking them ----

    static bool IsGenuine(Part part, byte[] data)
    {
        using (SHA256 sha = new SHA256Managed())
            return BitConverter.ToString(sha.ComputeHash(data)).Replace("-", "") == part.Sha256;
    }

    // The file's content, or null when it is missing or not Apple's.
    static byte[] Genuine(Part part, string file)
    {
        try
        {
            if (new FileInfo(file).Length != part.Size) return null;

            byte[] data = File.ReadAllBytes(file);

            return IsGenuine(part, data) ? data : null;
        }
        catch (Exception)
        {
            return null;
        }
    }

    public static byte[] ReadDriver(string file) { return Genuine(Driver, file); }

    // ---- installing the package (needs admin rights) ----

    [DllImport("newdev.dll", SetLastError = true, CharSet = CharSet.Unicode)] static extern bool DiInstallDriverW(IntPtr window, string inf, int flags, out bool restart);
    [DllImport("newdev.dll", SetLastError = true, CharSet = CharSet.Unicode)] static extern bool DiUninstallDriverW(IntPtr window, string inf, int flags, out bool restart);

    // Windows' own copy of the package, or null when it isn't installed.
    static string InstalledInf()
    {
        string store = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.System),
            "DriverStore\\FileRepository");
        try
        {
            foreach (string folder in Directory.GetDirectories(
                store,
                "applewirelessmouse.inf_amd64_*"))
            {
                string inf = Path.Combine(folder, Inf.Name);
                if (File.Exists(inf)) return inf;
            }
        }
        catch (Exception) { }

        return null;
    }

    public static bool Installed { get { return InstalledInf() != null; } }

    // Installs the package from the folder. work = a folder only administrators can change:
    // the files are checked in memory and written there, so nobody can exchange them.
    // False when the folder doesn't hold the whole package.
    public static bool Install(string folder, string work)
    {
        Directory.CreateDirectory(work);
        try
        {
            foreach (Part part in All)
            {
                byte[] data = Genuine(part, Path.Combine(folder, part.Name));
                if (data == null) return false;

                File.WriteAllBytes(Path.Combine(work, part.Name), data);
            }

            bool restart;
            bool done = DiInstallDriverW(
                IntPtr.Zero,
                Path.Combine(work, Inf.Name),
                0,
                out restart);
            // 259: added, but no mouse here needs it now
            if (!done && Marshal.GetLastWin32Error() != 259) throw new Win32Exception();

            return true;
        }
        finally
        {
            Directory.Delete(work, true);
        }
    }

    public static void Remove()
    {
        string inf = InstalledInf();
        if (inf == null) return;

        bool restart;
        if (!DiUninstallDriverW(IntPtr.Zero, inf, 0, out restart)) throw new Win32Exception();
    }
}
