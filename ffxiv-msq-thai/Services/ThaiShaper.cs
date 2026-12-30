using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace FfxivMsqThai.Services;

/// <summary>
/// Places Thai vowels and tone marks for ImGui, which draws characters one by one and shapes nothing.
/// The font has ready-made copies of each mark for each place it can stand (U+F700–U+F71A), so this picks the right copy.
/// </summary>
public static class ThaiShaper
{
    // Consonants with a tail going up on the right: marks above them move left.
    private const string TailUp = "ปฝฟ";
    // Consonants with a tail going down: vowels below them move further down.
    private const string TailDown = "ฎฏ";

    private const string VowelsAbove = "ัิีึื็ํ", VowelsAboveLeft = "\uF710\uF701\uF702\uF703\uF704\uF712\uF711";
    private const string VowelsBelow = "ฺุู", VowelsBelowLow = "\uF718\uF719\uF71A";
    // As written, a tone mark stands where it clears a vowel above. Without that vowel it belongs lower.
    private const string Tones = "่้๊๋์", TonesLeft = "\uF713\uF714\uF715\uF716\uF717",
                         TonesLow = "\uF70A\uF70B\uF70C\uF70D\uF70E", TonesLowLeft = "\uF705\uF706\uF707\uF708\uF709";
    private const char SaraAm = 'ำ', Nikhahit = 'ํ', SaraAa = 'า';

    // These never start a line; they belong to what is before them.
    private const string Trailing = "ะาำๅๆฯ,.!?:;)]}\"”’…";
    // And these never end one.
    private const string Leading = "เแโใไ([{“‘";

    public static string Shape(string text)
    {
        var shaped = new StringBuilder(text.Length + 4);
        var consonant = '\0';
        for (var i = 0; i < text.Length; i++)
        {
            var c = text[i];
            var next = i + 1 < text.Length ? text[i + 1] : '\0';
            var left = TailUp.Contains(consonant);
            int at;
            if (IsConsonant(c))
            {
                consonant = c;
                // These two lose their lower part when a vowel stands there.
                var below = VowelsBelow.Contains(next);
                shaped.Append(below && c == 'ญ' ? '\uF70F' : below && c == 'ฐ' ? '\uF700' : c);
            }
            else if ((at = VowelsAbove.IndexOf(c)) >= 0)
                shaped.Append(left ? VowelsAboveLeft[at] : c);
            else if ((at = VowelsBelow.IndexOf(c)) >= 0)
                shaped.Append(TailDown.Contains(consonant) ? VowelsBelowLow[at] : c);
            else if ((at = Tones.IndexOf(c)) >= 0)
            {
                var high = next == SaraAm || (i > 0 && (VowelsAbove.Contains(text[i - 1]) || Tones.Contains(text[i - 1])));
                shaped.Append(high ? (left ? TonesLeft[at] : c) : (left ? TonesLowLeft[at] : TonesLow[at]));
            }
            else if (c == SaraAm)
                shaped.Append(left ? VowelsAboveLeft[VowelsAbove.IndexOf(Nikhahit)] : Nikhahit).Append(SaraAa);
            else
            {
                consonant = '\0';
                // The game's own dash. Only the other one is in the Thai font.
                shaped.Append(c == '─' ? '—' : c);
            }
        }
        return shaped.ToString();
    }

    /// <summary>
    /// Shaped pieces a line can be broken between. The segmenter cuts wherever its dictionary ends, which can be
    /// inside a syllable, so pieces that cannot stand apart are put back together.
    /// </summary>
    public static string[] Words(IEnumerable<string> tokens)
    {
        var words = new List<string>();
        foreach (var part in tokens.SelectMany(SplitAfterSpaces))
        {
            if (words.Count > 0 && (IsMark(part[0]) || Trailing.Contains(part[0]) || Leading.Contains(words[^1][^1])))
                words[^1] += part;
            else
                words.Add(part);
        }
        return words.Select(Shape).ToArray();
    }

    /// <summary>
    /// Fills lines from left to right. A word wider than the line gets a line of its own.
    /// </summary>
    /// <returns>Where each line ends in <paramref name="widths"/>, not included.</returns>
    public static List<int> Wrap(IReadOnlyList<float> widths, float lineWidth)
    {
        var ends = new List<int>();
        var used = 0f;
        for (var i = 0; i < widths.Count; i++)
        {
            if (used > 0f && used + widths[i] > lineWidth)
            {
                ends.Add(i);
                used = 0f;
            }
            used += widths[i];
        }
        if (widths.Count > 0) ends.Add(widths.Count);
        return ends;
    }

    private static IEnumerable<string> SplitAfterSpaces(string token)
    {
        token = token.Replace('\n', ' ');
        var start = 0;
        for (var i = 0; i < token.Length; i++)
        {
            if (token[i] != ' ') continue;
            yield return token[start..(i + 1)];
            start = i + 1;
        }
        if (start < token.Length) yield return token[start..];
    }

    private static bool IsConsonant(char c) => c is >= 'ก' and <= 'ฮ';
    private static bool IsMark(char c) => VowelsAbove.Contains(c) || VowelsBelow.Contains(c) || Tones.Contains(c);
}
