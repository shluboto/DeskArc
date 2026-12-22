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
        readonly bool raisedSigns; // an accent on its own is a raised ^ or ~

        public OptionLayer(string keys, string plain, string shifted, bool raisedSigns)
        {
            this.keys = keys;
            this.plain = plain;
            this.shifted = shifted;
            this.raisedSigns = raisedSigns;
        }

        // The character, a combining accent that waits for the next letter, or 0.
        public char Of(int key, bool shift)
        {
            int index = keys.IndexOf((char)key);

            return index < 0 ? '\0' : (shift ? shifted : plain)[index];
        }

        // The sign a combining accent becomes when no letter follows.
        public char Alone(char accent)
        {
            return accent == '\u0301' ? '\u00B4'
                : accent == '\u0302' ? (raisedSigns ? '\u02C6' : '^')
                : accent == '\u0303' ? (raisedSigns ? '\u02DC' : '~')
                : accent == '\u0308' ? '\u00A8'
                : '`';
        }

        public static bool IsAccent(char character)
        {
            return character >= '\u0300' && character <= '\u036F';
        }
    }
}
