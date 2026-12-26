#nullable enable
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace N_m3u8DL_RE_GUI.Tests.Fixtures;

/// <summary>
/// Finds emoji and pictographs in UI text. The app draws icons as vector paths that follow
/// the theme; an emoji renders in its own colours, ignores the theme and is read aloud by
/// screen readers ("package Download").
/// </summary>
public static class Emoji
{
    /// <summary>Every emoji or pictograph rune in <paramref name="text"/>, in order.</summary>
    public static List<Rune> Find(string text) => text.EnumerateRunes().Where(IsEmoji).ToList();

    private static bool IsEmoji(Rune rune)
    {
        int cp = rune.Value;
        // U+2713 CHECK MARK is a text dingbat: it is not in Unicode's emoji-data, unlike U+2714.
        if (cp == 0x2713)
            return false;

        return cp is >= 0x1F000 and <= 0x1FAFF  // pictographs, emoticons, transport, symbols
            or >= 0x2600 and <= 0x27BF          // misc symbols and dingbats (⚙, ✕)
            or >= 0x2300 and <= 0x23FF          // misc technical (⏸, ⌛)
            or >= 0x2B00 and <= 0x2BFF          // misc symbols and arrows (⭐, ⬆)
            or 0xFE0E or 0xFE0F;                // variation selectors that force a presentation
    }

    /// <summary>"U+1F4E6 '📦', U+2699 '⚙'" for an assertion message.</summary>
    public static string Describe(IEnumerable<Rune> runes) =>
        string.Join(", ", runes.Select(r => $"U+{r.Value:X4} '{r}'"));
}
