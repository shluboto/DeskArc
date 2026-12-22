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
        readonly Stream stream;
        byte[] sendCipherKey;
        byte[] sendHmacKey;
        byte[] receiveCipherKey;
        byte[] receiveHmacKey;
        ulong sent;
        ulong received;

        Link(string host, int connectMs, int readMs, int port)
        {
            tcp = new TcpClient();
            try
            {
                IAsyncResult connecting = tcp.BeginConnect(host, port, null, null);
                if (!connecting.AsyncWaitHandle.WaitOne(connectMs))
                    throw new IOException("no answer from " + host);

                tcp.EndConnect(connecting);
                tcp.NoDelay = true;
                tcp.SendTimeout = 10000;
                tcp.ReceiveTimeout = readMs;
                stream = tcp.GetStream();
            }
            catch (Exception)
            {
                tcp.Close();
                throw;
            }
        }

        public void Dispose() { tcp.Close(); }

        // ---- frames ----
        void Write(byte[] data)
        {
            byte[] frame = new byte[data.Length + 4];
            frame[0] = (byte)(data.Length >> 24);
            frame[1] = (byte)(data.Length >> 16);
            frame[2] = (byte)(data.Length >> 8);
            frame[3] = (byte)data.Length;
            Buffer.BlockCopy(data, 0, frame, 4, data.Length);

            stream.Write(frame, 0, frame.Length);
        }

        byte[] Read()
        {
            byte[] header = Exactly(4);
            int length = header[0] << 24 | header[1] << 16 | header[2] << 8 | header[3];
            if (length < 0 || length > MaxFrame) throw new IOException("bad message");

            return Exactly(length);
        }

        byte[] Exactly(int length)
        {
            byte[] data = new byte[length];
            int offset = 0;
            while (offset < length)
            {
                int read = stream.Read(data, offset, length - offset);
                if (read <= 0) throw new EndOfStreamException();
                offset += read;
            }

            return data;
        }

        static byte[] Utf8(string text) { return Encoding.UTF8.GetBytes(text); }

        static string Base64(byte[] data) { return Convert.ToBase64String(data); }

        static byte[] Random(int length)
        {
            byte[] data = new byte[length];
            using (RNGCryptoServiceProvider generator = new RNGCryptoServiceProvider())
                generator.GetBytes(data);

            return data;
        }

        static byte[] Sha256(byte[] data)
        {
            using (SHA256 sha = new SHA256Managed()) return sha.ComputeHash(data);
        }

        static byte[] Hmac(byte[] key, params byte[][] parts)
        {
            using (HMACSHA256 hmac = new HMACSHA256(key)) return hmac.ComputeHash(Join(parts));
        }

        static byte[] Join(params byte[][] parts)
        {
            MemoryStream joined = new MemoryStream();
            foreach (byte[] part in parts) joined.Write(part, 0, part.Length);

            return joined.ToArray();
        }

        // Compares in constant time.
        static bool Same(byte[] first, byte[] second)
        {
            if (first.Length != second.Length) return false;

            int difference = 0;
            for (int i = 0; i < first.Length; i++) difference |= first[i] ^ second[i];

            return difference == 0;
        }

        static byte[] Count(ulong number)
        {
            byte[] data = new byte[8];
            for (int i = 7; i >= 0; i--)
            {
                data[i] = (byte)number;
                number >>= 8;
            }

            return data;
        }

        // ---- after the handshake: AES-256-CBC, then HMAC over a message counter, the IV
        // and the text ----
        void Send(string text)
        {
            using (AesManaged aes = new AesManaged())
            {
                aes.KeySize = 256;
                aes.Key = sendCipherKey;
                aes.IV = Random(16);
                byte[] plain = Utf8(text);
                byte[] cipher;
                using (ICryptoTransform encryptor = aes.CreateEncryptor())
                    cipher = encryptor.TransformFinalBlock(plain, 0, plain.Length);

                byte[] body = Join(aes.IV, cipher);

                Write(Join(body, Hmac(sendHmacKey, Count(sent++), body)));
            }
        }

        string Receive()
        {
            byte[] frame = Read();
            if (frame.Length < 64) throw new IOException("bad message");

            byte[] body = new byte[frame.Length - 32];
            byte[] hmac = new byte[32];
            byte[] iv = new byte[16];
            Buffer.BlockCopy(frame, 0, body, 0, body.Length);
            Buffer.BlockCopy(frame, body.Length, hmac, 0, 32);
            Buffer.BlockCopy(frame, 0, iv, 0, 16);
            if (!Same(hmac, Hmac(receiveHmacKey, Count(received++), body)))
                throw new IOException("message was changed on the way");

            using (AesManaged aes = new AesManaged())
            {
                aes.KeySize = 256;
                aes.Key = receiveCipherKey;
                aes.IV = iv;
                using (ICryptoTransform decryptor = aes.CreateDecryptor())
                {
                    byte[] plain = decryptor.TransformFinalBlock(body, 16, body.Length - 16);

                    return Encoding.UTF8.GetString(plain);
                }
            }
        }

        // ---- commands ----
        public static string Id(byte[] key)
        {
            string hex = BitConverter.ToString(Sha256(key), 0, 8);

            return hex.Replace("-", "").ToLowerInvariant();
        }

        // Opens an encrypted connection and sends one command; both sides prove that they
        // know the key.
        public static Link Open(string host, byte[] key, string command, int readMs)
        {
            return Open(host, key, command, readMs, Port);
        }

        public static Link Open(string host, byte[] key, string command, int readMs, int port)
        {
            Link link = new Link(host, ConnectMs, 10000, port);
            try
            {
                link.Handshake(key);
                link.tcp.ReceiveTimeout = readMs;
                link.Send(command);

                return link;
            }
            catch (Exception)
            {
                link.Dispose();
                throw;
            }
        }

        // Both prove with HMAC over fresh random numbers that they know the key, and derive
        // the keys of this connection from them.
        void Handshake(byte[] key)
        {
            byte[] pcRandom = Random(32);
            Write(Utf8("MB1 open\n" + Id(key) + "\n" + Base64(pcRandom)));
            string[] answer = Encoding.UTF8.GetString(Read()).Split('\n');
            if (answer.Length != 2)
                throw new IOException("the Mac doesn't know this PC any more");

            byte[] both = Join(pcRandom, Convert.FromBase64String(answer[0]));
            byte[] macProof = Convert.FromBase64String(answer[1]);
            if (!Same(macProof, Hmac(key, Utf8("server"), both)))
                throw new IOException("that is not the connected Mac");

            sendCipherKey = Hmac(key, Utf8("c-enc"), both);
            sendHmacKey = Hmac(key, Utf8("c-mac"), both);
            receiveCipherKey = Hmac(key, Utf8("s-enc"), both);
            receiveHmacKey = Hmac(key, Utf8("s-mac"), both);

            Write(Hmac(key, Utf8("client"), both));
        }

        // The next part of the answer, or null after the last one.
        public string Next()
        {
            string part = Receive();

            return part.StartsWith("L") ? part.Substring(1) : null;
        }

        // ---- connecting a PC and a Mac for the first time ----
        // The name of the Mac running MagicBridge at this address, or null.
        public static string Hello(string host) { return Hello(host, Port); }

        public static string Hello(string host, int port)
        {
            try
            {
                using (Link link = new Link(host, 2000, 3000, port))
                {
                    link.Write(Utf8("MB1 hello"));
                    string answer = Encoding.UTF8.GetString(link.Read());

                    return answer.StartsWith("MB1 ") ? answer.Substring(4) : null;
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
            using (Link link = new Link(host, 5000, 10000, port))
            {
                rsa.PersistKeyInCsp = false;
                byte[] pcRandom = Random(32);
                byte[] first = PairRequest(rsa, name, pcRandom);
                link.Write(first);

                byte[] second = link.Read();
                string[] answer = Encoding.UTF8.GetString(second).Split('\n');
                if (answer.Length != 2 || answer[0] == "no")
                    throw new IOException(answer.Length > 1 ? answer[1] : "the Mac refused");

                link.Write(pcRandom);

                byte[] hash = Sha256(Join(Sha256(first), Sha256(second), pcRandom));
                showCode(Code(hash));
                link.tcp.ReceiveTimeout = 180000;
                string[] end = Encoding.UTF8.GetString(link.Read()).Split('\n');
                if (end[0] != "ok")
                    throw new IOException("the Mac didn't allow the connection");

                byte[] key = rsa.Decrypt(Convert.FromBase64String(answer[1]), true);
                bool matches = key.Length == 32
                    && Same(Convert.FromBase64String(end[1]), Hmac(key, Utf8("paired"), hash));
                if (!matches) throw new IOException("the keys don't match");

                return key;
            }
        }

        // The PC's public key and the hash of its random number, which it reveals later.
        static byte[] PairRequest(RSACryptoServiceProvider rsa, string name, byte[] pcRandom)
        {
            RSAParameters publicKey = rsa.ExportParameters(false);

            return Utf8("MB1 pair\n"
                + name.Replace("\n", " ") + "\n"
                + Base64(publicKey.Modulus) + "\n"
                + Base64(publicKey.Exponent) + "\n"
                + Base64(Sha256(pcRandom)));
        }

        // The six digits both computers show.
        static string Code(byte[] hash)
        {
            uint code = (uint)hash[0] << 24
                | (uint)hash[1] << 16
                | (uint)hash[2] << 8
                | hash[3];

            return (code % 1000000).ToString("D6");
        }
    }
}
