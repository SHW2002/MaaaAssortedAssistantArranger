using System.Globalization;
using System.Text;

namespace Game_Daily_Routine_Launcher;

internal static class ReportTextWidth
{
    public static int Measure(string text)
    {
        var width = 0;
        for (var remaining = text.AsSpan(); !remaining.IsEmpty;)
        {
            var length = StringInfo.GetNextTextElementLength(remaining);
            width += MeasureElement(remaining[..length]);
            remaining = remaining[length..];
        }
        return width;
    }

    private static int MeasureElement(ReadOnlySpan<char> element)
    {
        var width = 0;
        foreach (var rune in element.EnumerateRunes())
        {
            // Count a combined emoji once, including variation selectors and keycaps.
            if (rune.Value is 0xFE0F or 0x20E3 || IsWide(rune.Value))
                return 2;
            if (Rune.GetUnicodeCategory(rune) is not (UnicodeCategory.NonSpacingMark or
                UnicodeCategory.EnclosingMark or UnicodeCategory.Format or UnicodeCategory.Control))
                width = 1;
        }
        return width;
    }

    private static bool IsWide(int value) => value is
        >= 0x1100 and <= 0x115F or
        0x2705 or 0x2728 or 0x274C or 0x2753 or 0x2754 or 0x2755 or 0x2757 or
        >= 0x2E80 and <= 0xA4CF and not 0x303F or
        >= 0xAC00 and <= 0xD7A3 or
        >= 0xF900 and <= 0xFAFF or
        >= 0xFE10 and <= 0xFE19 or
        >= 0xFE30 and <= 0xFE6F or
        >= 0xFF01 and <= 0xFF60 or
        >= 0xFFE0 and <= 0xFFE6 or
        >= 0x1F1E6 and <= 0x1F1FF or
        >= 0x1F300 and <= 0x1FAFF or
        >= 0x20000 and <= 0x3FFFD;
}
