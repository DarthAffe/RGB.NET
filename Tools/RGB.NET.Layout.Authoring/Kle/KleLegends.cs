using System;
using System.Collections.Frozen;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Globalization;
using System.Linq;
using System.Net;
using System.Text.RegularExpressions;

namespace RGB.NET.Layout.Authoring.Kle;

/// <summary>
/// Maps the legends of KLE keys to LED ids.
/// </summary>
/// <remarks>
/// A legend is compared as the set of its words in lower case, so "Caps Lock", "Caps\nLock" and "lock caps" are the same.
/// Some legends have more than one LED id, like Shift, they are given to the keys from left to right, skipping ids other keys have.
/// </remarks>
internal static partial class KleLegends
{
    #region Constants

    // The words of a legend are separated by spaces, LED ids with more than one are given from left to right
    private static readonly (string[] Legends, string[] Ids)[] ENTRIES =
    [
        (["esc", "escape"], ["Keyboard_Escape"]),
        (["~ `", "`"], ["Keyboard_GraveAccentAndTilde"]),
        (["! 1"], ["Keyboard_1"]), (["@ 2"], ["Keyboard_2"]), (["# 3"], ["Keyboard_3"]), (["$ 4"], ["Keyboard_4"]), (["% 5"], ["Keyboard_5"]),
        (["^ 6"], ["Keyboard_6"]), (["& 7"], ["Keyboard_7"]), (["* 8"], ["Keyboard_8"]), (["( 9"], ["Keyboard_9"]), ([") 0"], ["Keyboard_0"]),
        (["_ -"], ["Keyboard_MinusAndUnderscore"]), (["-"], ["Keyboard_MinusAndUnderscore", "Keyboard_NumMinus"]),
        (["+ =", "="], ["Keyboard_EqualsAndPlus"]), (["+"], ["Keyboard_EqualsAndPlus", "Keyboard_NumPlus"]),
        (["backspace", "back space", "bksp", "bspc", "⌫"], ["Keyboard_Backspace"]),
        (["tab", "⇥", "↹"], ["Keyboard_Tab"]),
        (["{ [", "["], ["Keyboard_BracketLeft"]), (["} ]", "]"], ["Keyboard_BracketRight"]), (["| \\", "\\"], ["Keyboard_Backslash"]),
        (["caps lock", "capslock", "caps", "⇪"], ["Keyboard_CapsLock"]),
        ([": ;", ";"], ["Keyboard_SemicolonAndColon"]), (["\" '", "'"], ["Keyboard_ApostropheAndDoubleQuote"]),
        (["~ #", "' #", "#"], ["Keyboard_NonUsTilde"]),
        (["enter", "return", "↵", "⏎", "⌤", "↩"], ["Keyboard_Enter", "Keyboard_NumEnter"]),
        (["shift", "⇧"], ["Keyboard_LeftShift", "Keyboard_RightShift"]),
        (["> <", "> < |"], ["Keyboard_NonUsBackslash"]),
        (["< ,", ","], ["Keyboard_CommaAndLessThan"]), (["> ."], ["Keyboard_PeriodAndBiggerThan"]), (["."], ["Keyboard_PeriodAndBiggerThan", "Keyboard_NumPeriodAndDelete"]),
        (["? /"], ["Keyboard_SlashAndQuestionMark"]), (["/"], ["Keyboard_SlashAndQuestionMark", "Keyboard_NumSlash"]),
        (["ctrl", "control", "ctl", "strg", "⌃"], ["Keyboard_LeftCtrl", "Keyboard_RightCtrl"]),
        (["win", "windows", "super", "gui", "meta", "cmd", "command", "os", "⌘", "⊞", "❖", "◆"], ["Keyboard_LeftGui", "Keyboard_RightGui"]),
        (["alt", "option", "opt", "⌥"], ["Keyboard_LeftAlt", "Keyboard_RightAlt"]),
        (["altgr", "alt gr"], ["Keyboard_RightAlt"]),
        (["space", "spacebar", "space bar", "␣"], ["Keyboard_Space"]),
        (["menu", "app", "apps", "application", "▤", "☰"], ["Keyboard_Application"]),
        (["fn", "func", "function"], ["Keyboard_Function"]),
        // JIS and KS, named after the USB keyboard usages
        (["¥", "yen", "| ¥"], ["Keyboard_International3"]), (["ろ", "ro", "\\ _", "\\ _ ろ"], ["Keyboard_International1"]),
        (["かな", "kana", "katakana hiragana", "カタカナ ひらがな"], ["Keyboard_International2"]),
        (["変換", "henkan"], ["Keyboard_International4"]), (["無変換", "muhenkan"], ["Keyboard_International5"]),
        (["한/영", "han/yeong", "hangul"], ["Keyboard_Lang1"]), (["한자", "hanja"], ["Keyboard_Lang2"]),
        (["prtsc", "prt sc", "prtscn", "prt scn", "prtscr", "print", "print screen", "print scrn", "psc", "sysrq", "prtsc sysrq", "prt sc sysrq", "print screen sysrq", "print screen sys rq",
          "printscr", "print scr", "printscr sysreq", "sysreq"],
         ["Keyboard_PrintScreen"]),
        (["scroll lock", "scrolllock", "scrlk", "scr lk", "scrl lk", "scroll"], ["Keyboard_ScrollLock"]),
        (["pause", "pause break", "break", "pause brk", "pau"], ["Keyboard_PauseBreak"]),
        (["insert", "ins"], ["Keyboard_Insert"]), (["home"], ["Keyboard_Home"]), (["page up", "pgup", "pg up"], ["Keyboard_PageUp"]),
        (["delete", "del", "⌦"], ["Keyboard_Delete"]), (["end"], ["Keyboard_End"]), (["page down", "page dn", "pgdn", "pg dn", "pgdown", "pg down"], ["Keyboard_PageDown"]),
        (["↑", "up"], ["Keyboard_ArrowUp"]), (["←", "left"], ["Keyboard_ArrowLeft"]), (["↓", "down"], ["Keyboard_ArrowDown"]), (["→", "right"], ["Keyboard_ArrowRight"]),
        (["num lock", "numlock", "num lk", "numlk", "num", "clear"], ["Keyboard_NumLock"]),
        (["*"], ["Keyboard_NumAsterisk"]),
        (["7 home"], ["Keyboard_Num7"]), (["8 ↑", "8 up"], ["Keyboard_Num8"]), (["9 pgup", "9 pg up", "9 page up"], ["Keyboard_Num9"]),
        (["4 ←", "4 left"], ["Keyboard_Num4"]), (["6 →", "6 right"], ["Keyboard_Num6"]),
        (["1 end"], ["Keyboard_Num1"]), (["2 ↓", "2 down"], ["Keyboard_Num2"]), (["3 pgdn", "3 pg dn", "3 page down"], ["Keyboard_Num3"]),
        (["0 ins", "0 insert"], ["Keyboard_Num0"]), ([". del", ". delete"], ["Keyboard_NumPeriodAndDelete"]),
        (["mute"], ["Keyboard_MediaMute"]), (["vol-", "vol -", "vol down", "volume down"], ["Keyboard_MediaVolumeDown"]),
        (["vol+", "vol +", "vol up", "volume up"], ["Keyboard_MediaVolumeUp"]),
        (["play", "play pause", "play/pause", "⏯"], ["Keyboard_MediaPlay"]), (["stop", "⏹"], ["Keyboard_MediaStop"]),
        (["prev", "previous", "prev track", "⏮"], ["Keyboard_MediaPreviousTrack"]), (["next", "next track", "⏭"], ["Keyboard_MediaNextTrack"])
    ];

    private static readonly FrozenDictionary<string, ImmutableArray<string>> TABLE = CreateTable();

    #endregion

    #region Properties & Fields

    /// <summary>
    /// Gets the legends of the table by their LED ids in the order of the table, for the guide. Letters, digits and function keys are not listed.
    /// </summary>
    internal static IEnumerable<(ImmutableArray<string> Ids, ImmutableArray<string> Legends)> Documented
        => ENTRIES.GroupBy(x => string.Join(' ', x.Ids), StringComparer.Ordinal)
                  .Select(x => (ImmutableArray.Create(x.First().Ids), x.SelectMany(y => y.Legends).ToImmutableArray()));

    #endregion

    #region Methods

    /// <summary>
    /// Normalizes a legend to the set of its words: HTML is removed, words are in lower case, sorted and separated by a space.
    /// </summary>
    /// <param name="legend">The legend as in the KLE file, with the positions separated by line breaks.</param>
    /// <returns>The normalized legend, empty if there are no words.</returns>
    internal static string Normalize(string legend)
        => string.Join(' ', GetParts(legend).SelectMany(x => x.Split(' ', StringSplitOptions.RemoveEmptyEntries))
                                            .Select(x => x.ToLowerInvariant())
                                            .Distinct(StringComparer.Ordinal)
                                            .Order(StringComparer.Ordinal));

    /// <summary>
    /// Gets the texts of a legend without HTML.
    /// </summary>
    /// <param name="legend">The legend as in the KLE file.</param>
    /// <returns>The non-empty texts of the legend positions.</returns>
    internal static IEnumerable<string> GetParts(string legend)
        => legend.Split('\n').Select(x => WebUtility.HtmlDecode(HtmlTag().Replace(x, " ")).Trim()).Where(x => x.Length > 0);

    /// <summary>
    /// Gets the LED ids a legend can be.
    /// </summary>
    /// <param name="legend">The legend as in the KLE file.</param>
    /// <param name="map">Legends mapped by the user, normalized, checked first.</param>
    /// <returns>The LED ids, empty if the legend is not known.</returns>
    internal static ImmutableArray<string> GetIds(string legend, IReadOnlyDictionary<string, string> map)
    {
        string normalized = Normalize(legend);
        if (map.TryGetValue(normalized, out string? mapped)) return [mapped];

        // A LED id as legend is that LED, so layouts can be written in KLE with ids
        foreach (string part in GetParts(legend))
            if (LedIdNames.TryGetName(part, out string? name))
                return [name];

        if (normalized.Length == 0) return [];
        if (TABLE.TryGetValue(normalized, out ImmutableArray<string> ids)) return ids;

        // Additional legends like the second meaning on international keyboards, the largest known part wins if it is clear
        string[] words = normalized.Split(' ');
        if (words.Length > 1)
        {
            KeyValuePair<string, ImmutableArray<string>>[] matches = TABLE.Where(x => x.Key.Split(' ').All(words.Contains))
                                                                          .GroupBy(x => x.Key.Count(c => c == ' '))
                                                                          .MaxBy(x => x.Key)?
                                                                          .DistinctBy(x => string.Join(' ', x.Value))
                                                                          .ToArray() ?? [];
            if (matches.Length == 1) return matches[0].Value;

            // A letter is the main legend, like "U" with "7" of a numpad layer
            KeyValuePair<string, ImmutableArray<string>>[] letters = matches.Where(x => (x.Key.Length == 1) && char.IsAsciiLetterLower(x.Key[0])).ToArray();
            if (letters.Length == 1) return letters[0].Value;
        }

        // Legends that are the name of a key, like "Home" or "Page Up"
        string joined = string.Concat(GetParts(legend)).Replace(" ", string.Empty);
        if (LedIdNames.TryGetName("Keyboard_" + joined, out string? keyboardName)) return [keyboardName];

        return [];
    }

    private static FrozenDictionary<string, ImmutableArray<string>> CreateTable()
    {
        Dictionary<string, ImmutableArray<string>> table = new(StringComparer.Ordinal);
        foreach ((string[] legends, string[] ids) in ENTRIES)
            foreach (string legend in legends)
                table.Add(Normalize(legend), [.. ids]);

        // Generated: letters, the digits that are also on the numpad and the function keys
        for (char c = 'a'; c <= 'z'; c++)
            table.Add(c.ToString(), [$"Keyboard_{char.ToUpperInvariant(c)}"]);

        for (int i = 0; i <= 9; i++)
            table.Add(i.ToString(CultureInfo.InvariantCulture), [$"Keyboard_{i}", $"Keyboard_Num{i}"]);

        for (int i = 1; i <= 24; i++)
            table.Add($"f{i}", [$"Keyboard_F{i}"]);

        return table.ToFrozenDictionary(StringComparer.Ordinal);
    }

    [GeneratedRegex("<[^>]*>")]
    private static partial Regex HtmlTag();

    #endregion
}
