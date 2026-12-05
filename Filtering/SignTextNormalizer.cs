using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using SignGuard.OpenMod.Models;

namespace SignGuard.OpenMod.Filtering
{
    public sealed class SignTextNormalizer
    {
        private static readonly Regex RichTextTagRegex = new Regex(
            @"</?[a-zA-Z][a-zA-Z0-9-]*(?:=[^>\r\n]*)?>",
            RegexOptions.Compiled | RegexOptions.CultureInvariant,
            TimeSpan.FromMilliseconds(50));

        private static readonly HashSet<char> ZeroWidthChars = new HashSet<char>
        {
            '\u00AD', '\u034F', '\u061C',
            '\u200B', '\u200C', '\u200D', '\u200E', '\u200F',
            '\u202A', '\u202B', '\u202C', '\u202D', '\u202E',
            '\u2060', '\u2061', '\u2062', '\u2063', '\u2064',
            '\u2066', '\u2067', '\u2068', '\u2069',
            '\u206A', '\u206B', '\u206C', '\u206D', '\u206E', '\u206F',
            '\uFEFF'
        };

        private static readonly Dictionary<char, char> HomoglyphMap = new Dictionary<char, char>
        {
            { '\u0430', 'a' }, { '\u0432', 'b' }, { '\u0441', 'c' }, { '\u0501', 'd' },
            { '\u0435', 'e' }, { '\u0451', 'e' }, { '\u0454', 'e' }, { '\u0493', 'f' },
            { '\u0261', 'g' }, { '\u04BB', 'h' }, { '\u043D', 'h' }, { '\u0456', 'i' },
            { '\u0457', 'i' }, { '\u04CF', 'i' }, { '\u0458', 'j' }, { '\u043A', 'k' },
            { '\u049B', 'k' }, { '\u043C', 'm' }, { '\u043E', 'o' }, { '\u04E9', 'o' },
            { '\u0440', 'p' }, { '\u051B', 'q' }, { '\u0455', 's' }, { '\u0442', 't' },
            { '\u0443', 'y' }, { '\u04AF', 'y' }, { '\u0445', 'x' }, { '\u051D', 'w' },
            { '\u03B1', 'a' }, { '\u03B2', 'b' }, { '\u03B5', 'e' }, { '\u03B6', 'z' },
            { '\u03B7', 'n' }, { '\u03B9', 'i' }, { '\u03BA', 'k' }, { '\u03BC', 'u' },
            { '\u03BD', 'v' }, { '\u03BF', 'o' }, { '\u03C1', 'p' }, { '\u03C2', 's' },
            { '\u03C3', 's' }, { '\u03C4', 't' }, { '\u03C5', 'u' }, { '\u03C7', 'x' },
            { '\u03C9', 'w' }, { '\u00DF', 's' }, { '\u00F8', 'o' }, { '\u0142', 'l' },
            { '\u0111', 'd' }, { '\u20AC', 'e' }, { '\u00A3', 'l' }, { '\u00A5', 'y' }
        };

        private readonly Dictionary<char, char> m_LeetMap;

        public SignTextNormalizer(IEnumerable<LeetMappingEntry>? leetEntries = null)
        {
            m_LeetMap = new Dictionary<char, char>();
            if (leetEntries != null)
            {
                foreach (LeetMappingEntry entry in leetEntries)
                {
                    if (entry == null || string.IsNullOrEmpty(entry.From) || string.IsNullOrEmpty(entry.To))
                        continue;

                    m_LeetMap[char.ToLowerInvariant(entry.From[0])] = char.ToLowerInvariant(entry.To[0]);
                }
            }

            if (m_LeetMap.Count == 0)
            {
                foreach (LeetMappingEntry entry in CreateDefaultLeetMap())
                {
                    m_LeetMap[entry.From[0]] = entry.To[0];
                }
            }
        }

        public static List<LeetMappingEntry> CreateDefaultLeetMap()
        {
            return new List<LeetMappingEntry>
            {
                new LeetMappingEntry("4", "a"),
                new LeetMappingEntry("@", "a"),
                new LeetMappingEntry("3", "e"),
                new LeetMappingEntry("1", "i"),
                new LeetMappingEntry("0", "o"),
                new LeetMappingEntry("5", "s"),
                new LeetMappingEntry("$", "s"),
                new LeetMappingEntry("7", "t"),
                new LeetMappingEntry("8", "b"),
                new LeetMappingEntry("9", "g")
            };
        }

        public readonly struct MappedChar
        {
            public MappedChar(char ch, int origStart, int origEnd)
            {
                Ch = ch;
                OrigStart = origStart;
                OrigEnd = origEnd;
            }

            public char Ch { get; }
            public int OrigStart { get; }
            public int OrigEnd { get; }
        }

        public sealed class NormalizedToken
        {
            public string Text { get; }
            public IReadOnlyList<MappedChar> Chars { get; }
            public int OrigStart => Chars.Count > 0 ? Chars[0].OrigStart : 0;
            public int OrigEnd => Chars.Count > 0 ? Chars[Chars.Count - 1].OrigEnd : 0;

            public NormalizedToken(string text, IReadOnlyList<MappedChar> chars)
            {
                Text = text;
                Chars = chars;
            }
        }

        public sealed class NormalizedVariant
        {
            public string NormalizedText { get; }
            public IReadOnlyList<MappedChar> NormalizedChars { get; }
            public IReadOnlyList<NormalizedToken> Tokens { get; }

            public NormalizedVariant(
                string normalizedText,
                IReadOnlyList<MappedChar> normalizedChars,
                IReadOnlyList<NormalizedToken> tokens)
            {
                NormalizedText = normalizedText;
                NormalizedChars = normalizedChars;
                Tokens = tokens;
            }
        }

        public string NormalizeRuleTerm(string term)
        {
            if (string.IsNullOrEmpty(term))
                return string.Empty;

            List<MappedChar> baseChars = RunSteps1To3(term);
            var sb = new StringBuilder(baseChars.Count);
            foreach (MappedChar mc in baseChars)
            {
                char ch = mc.Ch;
                if (m_LeetMap.TryGetValue(ch, out char mapped))
                    ch = mapped;

                if (char.IsLetterOrDigit(ch))
                    sb.Append(ch);
            }

            return sb.ToString();
        }

        public List<string> NormalizeWhitelistTokens(string entry)
        {
            var result = new List<string>();
            if (string.IsNullOrWhiteSpace(entry))
                return result;

            List<MappedChar> baseChars = RunSteps1To3(entry);
            NormalizedVariant variant = BuildVariant(baseChars, BangMode.Separator, oneAsL: false);
            foreach (NormalizedToken token in variant.Tokens)
            {
                if (!string.IsNullOrEmpty(token.Text))
                    result.Add(token.Text);
            }

            return result;
        }

        public List<NormalizedVariant> NormalizeWithVariants(string rawText)
        {
            var variants = new List<NormalizedVariant>();
            if (string.IsNullOrEmpty(rawText))
                return variants;

            List<MappedChar> baseChars = RunSteps1To3(rawText);

            bool hasBangOrPipe = false;
            bool hasOne = false;
            foreach (MappedChar mc in baseChars)
            {
                if (mc.Ch == '!' || mc.Ch == '|')
                    hasBangOrPipe = true;
                else if (mc.Ch == '1')
                    hasOne = true;
            }

            var seenTexts = new HashSet<string>(StringComparer.Ordinal);
            BangMode[] bangModes = hasBangOrPipe
                ? new[] { BangMode.Separator, BangMode.AsI, BangMode.InteriorI }
                : new[] { BangMode.Separator };

            bool[] oneModes = hasOne
                ? new[] { false, true }
                : new[] { false };

            foreach (BangMode bangMode in bangModes)
            {
                foreach (bool oneAsL in oneModes)
                {
                    NormalizedVariant variant = BuildVariant(baseChars, bangMode, oneAsL);
                    string signature = variant.NormalizedText + "\0" + JoinTokens(variant.Tokens);
                    if (seenTexts.Add(signature))
                    {
                        variants.Add(variant);
                    }
                }
            }

            return variants;
        }

        private enum BangMode
        {
            Separator,
            AsI,
            InteriorI
        }

        public static List<MappedChar> StripTagsAndInvisibleChars(string rawText)
        {
            var result = new List<MappedChar>(rawText.Length);
            if (string.IsNullOrEmpty(rawText))
                return result;

            MatchCollection tagMatches = RichTextTagRegex.Matches(rawText);
            int cursor = 0;

            void AppendSlice(int start, int end)
            {
                for (int i = start; i < end; i++)
                {
                    char rawChar = rawText[i];
                    if (ZeroWidthChars.Contains(rawChar))
                        continue;

                    if (rawChar == '\r' || rawChar == '\n' || rawChar == '\t' || char.IsWhiteSpace(rawChar))
                    {
                        result.Add(new MappedChar(' ', i, i));
                        continue;
                    }

                    if (char.IsControl(rawChar))
                        continue;

                    result.Add(new MappedChar(rawChar, i, i));
                }
            }

            foreach (Match m in tagMatches)
            {
                AppendSlice(cursor, m.Index);
                cursor = m.Index + m.Length;
            }
            AppendSlice(cursor, rawText.Length);
            return result;
        }

        private static List<MappedChar> RunSteps1To3(string rawText)
        {
            List<MappedChar> step1 = StripTagsAndInvisibleChars(rawText);

            var result = new List<MappedChar>(step1.Count);
            foreach (MappedChar item in step1)
            {
                char rawChar = item.Ch;
                if (rawChar == ' ')
                {
                    result.Add(item);
                    continue;
                }

                char preLower = (rawChar == 'İ' || rawChar == 'I' || rawChar == 'ı')
                    ? 'i'
                    : char.ToLowerInvariant(rawChar);

                string decomposed = preLower.ToString().Normalize(NormalizationForm.FormD);
                foreach (char dc in decomposed)
                {
                    if (CharUnicodeInfo.GetUnicodeCategory(dc) == UnicodeCategory.NonSpacingMark)
                        continue;

                    if (ZeroWidthChars.Contains(dc))
                        continue;

                    char c = char.ToLowerInvariant(dc);
                    if (c == 'ı')
                        c = 'i';

                    if (HomoglyphMap.TryGetValue(c, out char latin))
                        c = latin;

                    result.Add(new MappedChar(c, item.OrigStart, item.OrigEnd));
                }
            }

            return result;
        }

        private NormalizedVariant BuildVariant(List<MappedChar> baseChars, BangMode bangMode, bool oneAsL)
        {
            var step4 = new List<MappedChar>(baseChars.Count);
            var sbText = new StringBuilder(baseChars.Count);

            for (int i = 0; i < baseChars.Count; i++)
            {
                MappedChar item = baseChars[i];
                char c = item.Ch;

                if (c == '!' || c == '|')
                {
                    switch (bangMode)
                    {
                        case BangMode.AsI:
                            c = 'i';
                            break;
                        case BangMode.InteriorI:
                            c = IsInteriorBang(baseChars, i) ? 'i' : ' ';
                            break;
                        default:
                            c = ' ';
                            break;
                    }
                }
                else if (oneAsL && c == '1')
                {
                    c = 'l';
                }
                else if (m_LeetMap.TryGetValue(c, out char leetMapped))
                {
                    c = leetMapped;
                }

                step4.Add(new MappedChar(c, item.OrigStart, item.OrigEnd));
                sbText.Append(c);
            }

            var rawTokens = new List<NormalizedToken>();
            var currentChars = new List<MappedChar>();
            var currentText = new StringBuilder();

            foreach (MappedChar mc in step4)
            {
                if (char.IsLetterOrDigit(mc.Ch))
                {
                    currentChars.Add(mc);
                    currentText.Append(mc.Ch);
                }
                else if (currentChars.Count > 0)
                {
                    rawTokens.Add(new NormalizedToken(currentText.ToString(), new List<MappedChar>(currentChars)));
                    currentChars.Clear();
                    currentText.Clear();
                }
            }

            if (currentChars.Count > 0)
            {
                rawTokens.Add(new NormalizedToken(currentText.ToString(), new List<MappedChar>(currentChars)));
            }

            var mergedTokens = new List<NormalizedToken>(rawTokens.Count);
            int idx = 0;
            while (idx < rawTokens.Count)
            {
                if (rawTokens[idx].Text.Length == 1)
                {
                    int end = idx + 1;
                    while (end < rawTokens.Count && rawTokens[end].Text.Length == 1)
                    {
                        end++;
                    }

                    if (end - idx > 1)
                    {
                        var mergedBuilder = new StringBuilder(end - idx);
                        var mergedChars = new List<MappedChar>(end - idx);
                        for (int j = idx; j < end; j++)
                        {
                            mergedBuilder.Append(rawTokens[j].Text);
                            mergedChars.AddRange(rawTokens[j].Chars);
                        }
                        mergedTokens.Add(new NormalizedToken(mergedBuilder.ToString(), mergedChars));
                        idx = end;
                        continue;
                    }
                }

                mergedTokens.Add(rawTokens[idx]);
                idx++;
            }

            return new NormalizedVariant(sbText.ToString(), step4, mergedTokens);
        }

        private static bool IsInteriorBang(List<MappedChar> chars, int index)
        {
            bool hasLeft = false;
            for (int i = index - 1; i >= 0; i--)
            {
                char c = chars[i].Ch;
                if (char.IsWhiteSpace(c))
                    break;
                if (c != '!' && c != '|')
                {
                    hasLeft = char.IsLetterOrDigit(c) || c == '@' || c == '$';
                    if (hasLeft) break;
                }
            }

            if (!hasLeft)
                return false;

            for (int i = index + 1; i < chars.Count; i++)
            {
                char c = chars[i].Ch;
                if (char.IsWhiteSpace(c))
                    break;
                if (c != '!' && c != '|')
                {
                    if (char.IsLetterOrDigit(c) || c == '@' || c == '$')
                        return true;
                }
            }

            return false;
        }

        private static string JoinTokens(IReadOnlyList<NormalizedToken> tokens)
        {
            var sb = new StringBuilder();
            for (int i = 0; i < tokens.Count; i++)
            {
                if (i > 0) sb.Append(' ');
                sb.Append(tokens[i].Text);
            }
            return sb.ToString();
        }
    }
}
