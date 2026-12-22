// MagicBridge - what the Option key types on one keyboard layout. No Windows calls in here.
namespace MagicBridge
{
    // The keys as Windows' virtual keys, and what each types with Option and with Shift and
    // Option, in the same order.
    class OptionLayer
    {
        readonly string keys;
        readonly string plain;
        readonly string shifted;

        public OptionLayer(string keys, string plain, string shifted)
        {
            this.keys = keys;
            this.plain = plain;
            this.shifted = shifted;
        }

        // The character, a combining accent that waits for the next letter, or 0.
        public char Of(int key, bool shift)
        {
            int index = keys.IndexOf((char)key);

            return index < 0 ? '\0' : (shift ? shifted : plain)[index];
        }

        public static bool IsAccent(char character)
        {
            return character >= '\u0300' && character <= '\u036F';
        }
    }
}
