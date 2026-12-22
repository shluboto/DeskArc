// MagicBridge - the encrypted connection to the Mac app. The protocol is described in
// AGENTS.md.
using System;
using System.IO;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;

namespace MagicBridge
{
    public sealed class Link : IDisposable
    {
        public static int Port = 48216, ConnectMs = 5000;
        const int MaxFrame = 1 << 20;
        readonly TcpClient tcp;
        readonly Stream net;
        byte[] encOut, macOut, encIn, macIn;
        ulong sent, received;

        Link(string host, int connectMs, int readMs, int port)
        {
            tcp = new TcpClient();
            try
            {
                IAsyncResult r = tcp.BeginConnect(host, port, null, null);
                if (!r.AsyncWaitHandle.WaitOne(connectMs))
                    throw new IOException("no answer from " + host);
                tcp.EndConnect(r);
                tcp.NoDelay = true;
                tcp.SendTimeout = 10000;
                tcp.ReceiveTimeout = readMs;
                net = tcp.GetStream();
            }
            catch (Exception)
            {
                tcp.Close();
                throw;
            }
        }

        public void Dispose() { tcp.Close(); }

        // ---- frames ----
        void Write(byte[] b)
        {
            byte[] f = new byte[b.Length + 4];
            f[0] = (byte)(b.Length >> 24);
            f[1] = (byte)(b.Length >> 16);
            f[2] = (byte)(b.Length >> 8);
            f[3] = (byte)b.Length;
            Buffer.BlockCopy(b, 0, f, 4, b.Length);
            net.Write(f, 0, f.Length);
        }

        byte[] Read()
        {
            byte[] h = Exactly(4);
            int n = h[0] << 24 | h[1] << 16 | h[2] << 8 | h[3];
            if (n < 0 || n > MaxFrame) throw new IOException("bad message");
            return Exactly(n);
        }

        byte[] Exactly(int n)
        {
            byte[] b = new byte[n];
            int p = 0;
            while (p < n)
            {
                int r = net.Read(b, p, n - p);
                if (r <= 0) throw new EndOfStreamException();
                p += r;
            }
            return b;
        }

        static byte[] Utf(string s) { return Encoding.UTF8.GetBytes(s); }

        static string B64(byte[] b) { return Convert.ToBase64String(b); }

        static byte[] Random(int n)
        {
            byte[] b = new byte[n];
            using (RNGCryptoServiceProvider r = new RNGCryptoServiceProvider()) r.GetBytes(b);
            return b;
        }

        static byte[] Sha(byte[] b)
        {
            using (SHA256 h = new SHA256Managed()) return h.ComputeHash(b);
        }

        static byte[] Hmac(byte[] key, params byte[][] parts)
        {
            using (HMACSHA256 h = new HMACSHA256(key)) return h.ComputeHash(Join(parts));
        }

        static byte[] Join(params byte[][] parts)
        {
            MemoryStream m = new MemoryStream();
            foreach (byte[] p in parts) m.Write(p, 0, p.Length);
            return m.ToArray();
        }

        static bool Same(byte[] a, byte[] b)
        {
            if (a.Length != b.Length) return false;
            int d = 0;
            for (int i = 0; i < a.Length; i++) d |= a[i] ^ b[i];
            return d == 0;
        }

        static byte[] Count(ulong n)
        {
            byte[] b = new byte[8];
            for (int i = 7; i >= 0; i--)
            {
                b[i] = (byte)n;
                n >>= 8;
            }
            return b;
        }

        // ---- after the handshake: AES-256-CBC, then HMAC over a message counter, the IV
        // and the text ----
        void Send(string text)
        {
            using (AesManaged a = new AesManaged())
            {
                a.KeySize = 256;
                a.Key = encOut;
                a.IV = Random(16);
                byte[] t = Utf(text), c;
                using (ICryptoTransform e = a.CreateEncryptor())
                    c = e.TransformFinalBlock(t, 0, t.Length);
                byte[] body = Join(a.IV, c);
                Write(Join(body, Hmac(macOut, Count(sent++), body)));
            }
        }

        string Receive()
        {
            byte[] f = Read();
            if (f.Length < 64) throw new IOException("bad message");
            byte[] body = new byte[f.Length - 32], mac = new byte[32], iv = new byte[16];
            Buffer.BlockCopy(f, 0, body, 0, body.Length);
            Buffer.BlockCopy(f, body.Length, mac, 0, 32);
            Buffer.BlockCopy(f, 0, iv, 0, 16);
            if (!Same(mac, Hmac(macIn, Count(received++), body)))
                throw new IOException("message was changed on the way");
            using (AesManaged a = new AesManaged())
            {
                a.KeySize = 256;
                a.Key = encIn;
                a.IV = iv;
                using (ICryptoTransform d = a.CreateDecryptor())
                    return Encoding.UTF8.GetString(
                        d.TransformFinalBlock(body, 16, body.Length - 16));
            }
        }

        // ---- commands ----
        public static string Id(byte[] key)
        {
            return BitConverter.ToString(Sha(key), 0, 8).Replace("-", "").ToLowerInvariant();
        }

        // Opens an encrypted connection and sends one command; both sides prove that they
        // know the key.
        public static Link Open(string host, byte[] key, string cmd, int readMs)
        {
            return Open(host, key, cmd, readMs, Port);
        }

        public static Link Open(string host, byte[] key, string cmd, int readMs, int port)
        {
            Link l = new Link(host, ConnectMs, 10000, port);
            try
            {
                byte[] nc = Random(32);
                l.Write(Utf("MB1 open\n" + Id(key) + "\n" + B64(nc)));
                string[] a = Encoding.UTF8.GetString(l.Read()).Split('\n');
                if (a.Length != 2)
                    throw new IOException("the Mac doesn't know this PC any more");
                byte[] both = Join(nc, Convert.FromBase64String(a[0]));
                if (!Same(Convert.FromBase64String(a[1]), Hmac(key, Utf("server"), both)))
                    throw new IOException("that is not the connected Mac");
                l.encOut = Hmac(key, Utf("c-enc"), both);
                l.macOut = Hmac(key, Utf("c-mac"), both);
                l.encIn = Hmac(key, Utf("s-enc"), both);
                l.macIn = Hmac(key, Utf("s-mac"), both);
                l.Write(Hmac(key, Utf("client"), both));
                l.tcp.ReceiveTimeout = readMs;
                l.Send(cmd);
                return l;
            }
            catch (Exception)
            {
                l.Dispose();
                throw;
            }
        }

        // The next part of the answer, or null after the last one.
        public string Next()
        {
            string s = Receive();
            return s.StartsWith("L") ? s.Substring(1) : null;
        }

        // ---- connecting a PC and a Mac for the first time ----
        // The name of the Mac running MagicBridge at this address, or null.
        public static string Hello(string host) { return Hello(host, Port); }

        public static string Hello(string host, int port)
        {
            try
            {
                using (Link l = new Link(host, 2000, 3000, port))
                {
                    l.Write(Utf("MB1 hello"));
                    string a = Encoding.UTF8.GetString(l.Read());
                    return a.StartsWith("MB1 ") ? a.Substring(4) : null;
                }
            }
            catch (Exception)
            {
                return null;
            }
        }

        // Both computers show the same code; the key counts once the Mac's user has
        // allowed it.
        public static byte[] Pair(string host, string name, Action<string> showCode)
        {
            return Pair(host, name, showCode, Port);
        }

        public static byte[] Pair(string host, string name, Action<string> showCode, int port)
        {
            using (RSACryptoServiceProvider rsa = new RSACryptoServiceProvider(2048))
            using (Link l = new Link(host, 5000, 10000, port))
            {
                rsa.PersistKeyInCsp = false;
                RSAParameters p = rsa.ExportParameters(false);
                byte[] np = Random(32);
                byte[] first = Utf("MB1 pair\n"
                    + name.Replace("\n", " ") + "\n"
                    + B64(p.Modulus) + "\n"
                    + B64(p.Exponent) + "\n"
                    + B64(Sha(np)));
                l.Write(first);

                byte[] second = l.Read();
                string[] a = Encoding.UTF8.GetString(second).Split('\n');
                if (a.Length != 2 || a[0] == "no")
                    throw new IOException(a.Length > 1 ? a[1] : "the Mac refused");
                l.Write(np);

                byte[] h = Sha(Join(Sha(first), Sha(second), np));
                uint code = (uint)h[0] << 24 | (uint)h[1] << 16 | (uint)h[2] << 8 | h[3];
                showCode((code % 1000000).ToString("D6"));
                l.tcp.ReceiveTimeout = 180000;
                string[] end = Encoding.UTF8.GetString(l.Read()).Split('\n');
                if (end[0] != "ok")
                    throw new IOException("the Mac didn't allow the connection");

                byte[] key = rsa.Decrypt(Convert.FromBase64String(a[1]), true);
                if (key.Length != 32
                    || !Same(Convert.FromBase64String(end[1]), Hmac(key, Utf("paired"), h)))
                    throw new IOException("the keys don't match");
                return key;
            }
        }
    }
}
