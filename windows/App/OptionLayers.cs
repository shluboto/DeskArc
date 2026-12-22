// What Option types on a Mac, for the Windows key in the same place. Written by
// tools/option-layers.swift from macOS' own keyboard layouts: don't edit it by hand. Each line
// is a row of keys. 0 is a key that types nothing here, such as the Apple logo; a combining
// accent (\u03xx) waits for the next letter.
namespace MagicBridge
{
    static class OptionLayers
    {
        public static readonly OptionLayer German = new OptionLayer(
            "\u00DC1234567890\u00DB\u00DD"
                + "QWERTZUIOP\u00BA\u00BB"
                + "ASDFGHJKL\u00C0\u00DE\u00BF"
                + "\u00E2YXCVBNM\u00BC\u00BE\u00BD",
            "\u201E\u00A1\u201C\u00B6\u00A2[]|{}\u2260\u00BF'"
                + "\u00AB\u2211\u20AC\u00AE\u2020\u03A9\u0308\u2044\u00F8\u03C0\u2022\u00B1"
                + "\u00E5\u201A\u2202\u0192\u00A9\u00AA\u00BA\u2206@\u0153\u00E6\u2018"
                + "\u2264\u00A5\u2248\u00E7\u221A\u222B\u0303\u00B5\u221E\u2026\u2013",
            "\u201C\u00AC\u201D#\u00A3\uFB01\u0302\u005C\u02DC\u00B7\u00AF\u02D9\u02DA"
                + "\u00BB\u201E\u2030\u00B8\u02DD\u02C7\u00C1\u00DB\u00D8\u220F\u00B0\u0000"
                + "\u00C5\u00CD\u2122\u00CF\u00CC\u00D3\u0131\u02C6\uFB02\u0152\u00C6\u2019"
                + "\u2265\u2021\u00D9\u00C7\u25CA\u2039\u203A\u02D8\u02DB\u00F7\u2014");

        public static readonly OptionLayer US = new OptionLayer(
            "\u00001234567890\u00BD\u00BB"
                + "QWERTYUIOP\u00DB\u00DD"
                + "ASDFGHJKL\u00BA\u00DE\u00DC"
                + "\u00C0ZXCVBNM\u00BC\u00BE\u00BF",
            "\u00A7\u00A1\u2122\u00A3\u00A2\u221E\u00A7\u00B6\u2022\u00AA\u00BA\u2013\u2260"
                + "\u0153\u2211\u0301\u00AE\u2020\u00A5\u0308\u0302\u00F8\u03C0\u201C\u2018"
                + "\u00E5\u00DF\u2202\u0192\u00A9\u02D9\u2206\u02DA\u00AC\u2026\u00E6\u00AB"
                + "\u0300\u03A9\u2248\u00E7\u221A\u222B\u0303\u00B5\u2264\u2265\u00F7",
            "\u00B1\u2044\u20AC\u2039\u203A\uFB01\uFB02\u2021\u00B0\u00B7\u201A\u2014\u00B1"
                + "\u0152\u201E\u00B4\u2030\u02C7\u00C1\u00A8\u02C6\u00D8\u220F\u201D\u2019"
                + "\u00C5\u00CD\u00CE\u00CF\u02DD\u00D3\u00D4\u0000\u00D2\u00DA\u00C6\u00BB"
                + "`\u00B8\u02DB\u00C7\u25CA\u0131\u02DC\u00C2\u00AF\u02D8\u00BF");

        public static readonly OptionLayer UK = new OptionLayer(
            "\u00001234567890\u00BD\u00BB"
                + "QWERTYUIOP\u00DB\u00DD"
                + "ASDFGHJKL\u00BA\u00C0\u00DE"
                + "\u00DFZXCVBNM\u00BC\u00BE\u00BF",
            "\u0000\u00A1\u20AC#\u00A2\u221E\u00A7\u00B6\u2022\u00AA\u00BA\u2013\u2260"
                + "\u0153\u2211\u0301\u00AE\u2020\u00A5\u0308\u0302\u00F8\u03C0\u201C\u2018"
                + "\u00E5\u00DF\u2202\u0192\u00A9\u02D9\u2206\u02DA\u00AC\u2026\u00E6\u00AB"
                + "\u0300\u03A9\u2248\u00E7\u221A\u222B\u0303\u00B5\u2264\u2265\u00F7",
            "\u0000\u2044\u2122\u2039\u203A\uFB01\uFB02\u2021\u00B0\u00B7\u201A\u2014\u00B1"
                + "\u0152\u201E\u2030\u00C2\u00CA\u00C1\u00CB\u00C8\u00D8\u220F\u201D\u2019"
                + "\u00C5\u00CD\u00CE\u00CF\u00CC\u00D3\u00D4\u0000\u00D2\u00DA\u00C6\u00BB"
                + "\u0178\u00DB\u00D9\u00C7\u25CA\u0131\u02C6\u02DC\u00AF\u02D8\u00BF");

        public static readonly OptionLayer SwissGerman = new OptionLayer(
            "\u00BF1234567890\u00DB\u00DD"
                + "QWERTZUIOP\u00BA\u00C0"
                + "ASDFGHJKL\u00DE\u00DC\u00DF"
                + "\u00E2YXCVBNM\u00BC\u00BE\u00BD",
            "\uFB01\u00B1\u201C#\u00C7[]|{}\u2260\u00BF\u0301"
                + "\u0153\u2211\u20AC\u00AE\u2020\u03A9\u00B0\u00A1\u00F8\u03C0\u00A7\u2018"
                + "\u00E5\u00DF\u2202\u0192@\u00AA\u00BA\u2206\u00AC\u00A2\u00E6\u00B6"
                + "\u2264\u00A5\u2248\u00A9\u221A\u222B\u0303\u00B5\u00AB\u2026\u2013",
            "\u2030\u221E\u201D\u2039\u2044[]\u005C\u00D2\u00D4\u00DA\u0000^"
                + "\u0152\u00C1\u00CB\u00C8\u00CE\u00CD\u00D9\u0131\u00D8\u220F\u00FF\u2019"
                + "\u00C5\uFB01\uFB02\u2021\u201A\u00B7\u02DC\u00AF\u02C6\u02D8\u00C6\u2022"
                + "\u2265\u0178\u2122\u0000\u25CA\u0000\u02D9\u02DA\u00BB\u00F7\u2014");

        public static readonly OptionLayer French = new OptionLayer(
            "\u00DE1234567890\u00DB\u00BB"
                + "AZERTYUIOP\u00DD\u00BA"
                + "QSDFGHJKLM\u00C0\u00DC"
                + "\u00E2WXCVBN\u00BC\u00BE\u00BF\u00DF",
            "\u2022\u0000\u00EB\u201C\u2018{\u00B6\u00AB\u00A1\u00C7\u00F8}\u2014"
                + "\u00E6\u00C2\u00EA\u00AE\u2020\u00DA\u00BA\u00EE\u0153\u03C0\u00F4\u20AC"
                + "\u2021\u00D2\u2202\u0192\uFB01\u00CC\u00CF\u00C8\u00AC\u00B5\u00D9@"
                + "\u2264\u2039\u2248\u00A9\u25CA\u00DF\u0303\u221E\u2026\u00F7\u2260",
            "\u0178\u0301\u201E\u201D\u2019[\u00E5\u00BB\u00DB\u00C1\u00D8]\u2013"
                + "\u00C6\u00C5\u00CA\u201A\u2122\u0178\u00AA\u00EF\u0152\u220F\u00D4\u00A5"
                + "\u03A9\u2211\u2206\u00B7\uFB02\u00CE\u00CD\u00CB|\u00D3\u2030#"
                + "\u2265\u203A\u2044\u00A2\u221A\u222B\u0131\u00BF\u2022\u005C\u00B1");
    }
}
