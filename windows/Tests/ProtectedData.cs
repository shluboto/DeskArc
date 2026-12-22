// Windows' DPAPI, which Config uses to seal the Mac's key, exists only on Windows. This
// stand-in lets Config's own logic run on any computer: it changes the bytes reversibly, so
// the tests still see that the key isn't stored as it is. The app itself uses the real one.
namespace System.Security.Cryptography
{
    public enum DataProtectionScope
    {
        CurrentUser,
        LocalMachine,
    }

    public static class ProtectedData
    {
        public static byte[] Protect(byte[] data, byte[] entropy, DataProtectionScope scope)
        {
            return Flip(data);
        }

        public static byte[] Unprotect(byte[] data, byte[] entropy, DataProtectionScope scope)
        {
            if (data.Length < 4) throw new CryptographicException("not sealed");

            return Flip(data);
        }

        static byte[] Flip(byte[] data)
        {
            byte[] flipped = new byte[data.Length];
            for (int i = 0; i < data.Length; i++) flipped[i] = (byte)(data[i] ^ 0x5A);

            return flipped;
        }
    }
}
