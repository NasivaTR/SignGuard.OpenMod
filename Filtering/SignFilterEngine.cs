using System;
using System.Collections.Generic;
using System.Text;
using System.Text.RegularExpressions;
using SignGuard.OpenMod.Models;

namespace SignGuard.OpenMod.Filtering
{
    public sealed class SignFilterEngine
    {
        public const int MaxSignUtf8Bytes = 230;
        public const int MaxSignNewlines = 8;
        private static readonly TimeSpan RegexTimeout = TimeSpan.FromMilliseconds(50);

        private const string DotSep = @"(?:\.|\(\.\)|\[\.\]|\[dot\]|\(dot\))";

        private static readonly Regex LinkRegex = new Regex(
            @"(?:https?://\S+|" +
            @"www\s*" + DotSep + @"\s*[a-z0-9-]+(?:\s*" + DotSep + @"\s*[a-z0-9-]+)+(?:/\S*)?|" +
            @"(?:discord\s*" + DotSep + @"\s*(?:gg|com\s*/\s*invite)|discordapp\s*" + DotSep + @"\s*com\s*/\s*invite|dsc\s*" + DotSep + @"\s*gg|t\s*" + DotSep + @"\s*me|bit\s*" + DotSep + @"\s*ly|tinyurl\s*" + DotSep + @"\s*com)(?:\s*/\s*[a-z0-9_-]+)?|" +
            @"\b[a-z0-9-]{2,}\s*" + DotSep + @"\s*(?:com|net|org|gg|xyz|io|co|me|tr|ru|de|tk|ml|ga|cf|info|biz|tv|cc|pw|club|online|site|store|shop|app|dev|link|live|pro|vip|fun|top|icu|click)\b(?:/\S*)?)",
            RegexOptions.Compiled | RegexOptions.CultureInvariant | RegexOptions.IgnoreCase,
            RegexTimeout);

        private static readonly Regex IpAddressRegex = new Regex(
            @"\b(?:(?:25[0-5]|2[0-4]\d|1?\d\d?)\.){3}(?:25[0-5]|2[0-4]\d|1?\d\d?)(?::\d{1,5})?\b",
            RegexOptions.Compiled | RegexOptions.CultureInvariant,
            RegexTimeout);

        private sealed class CompiledBannedRule
        {
            public string RawWord { get; }
            public MatchMode Mode { get; }
            public Regex Pattern { get; }

            public CompiledBannedRule(string rawWord, MatchMode mode, Regex pattern)
            {
                RawWord = rawWord;
                Mode = mode;
                Pattern = pattern;
            }
        }

        private sealed class CompiledCustomRegex
        {
            public string RawPattern { get; }
            public Regex Pattern { get; }

            public CompiledCustomRegex(string rawPattern, Regex pattern)
            {
                RawPattern = rawPattern;
                Pattern = pattern;
            }
        }

        private readonly struct TextSpan
        {
            public TextSpan(int start, int end)
            {
                Start = start;
                End = end;
            }

            public int Start { get; }
            public int End { get; }
        }

        private readonly SignTextNormalizer m_Normalizer;
        private readonly bool m_BlockLinks;
        private readonly bool m_BlockIpAddresses;
        private readonly List<string> m_AllowedDomains = new List<string>();
        private readonly List<CompiledBannedRule> m_BannedRules = new List<CompiledBannedRule>();
        private readonly List<CompiledCustomRegex> m_CustomRegexes = new List<CompiledCustomRegex>();
        private readonly HashSet<string> m_WhitelistedTokens = new HashSet<string>(StringComparer.Ordinal);
        private readonly List<List<string>> m_WhitelistedPhrases = new List<List<string>>();

        public SignFilterEngine(
            IEnumerable<BannedWordEntry>? bannedWords,
            IEnumerable<string>? whitelist,
            IEnumerable<string>? customRegexes,
            IEnumerable<LeetMappingEntry>? leetMap = null,
            Action<string>? onWarning = null,
            bool blockLinks = false,
            bool blockIpAddresses = false,
            IEnumerable<string>? allowedDomains = null)
        {
            m_Normalizer = new SignTextNormalizer(leetMap);
            m_BlockLinks = blockLinks;
            m_BlockIpAddresses = blockIpAddresses;

            if (allowedDomains != null)
            {
                foreach (string domain in allowedDomains)
                {
                    if (!string.IsNullOrWhiteSpace(domain))
                        m_AllowedDomains.Add(domain.Trim().ToLowerInvariant());
                }
            }

            if (whitelist != null)
            {
                foreach (string entry in whitelist)
                {
                    List<string> tokens = m_Normalizer.NormalizeWhitelistTokens(entry);
                    if (tokens.Count == 1)
                        m_WhitelistedTokens.Add(tokens[0]);
                    else if (tokens.Count > 1)
                        m_WhitelistedPhrases.Add(tokens);
                }
            }

            if (bannedWords != null)
            {
                foreach (BannedWordEntry entry in bannedWords)
                {
                    if (entry == null || string.IsNullOrWhiteSpace(entry.Word))
                        continue;

                    string normalized = m_Normalizer.NormalizeRuleTerm(entry.Word);
                    if (string.IsNullOrEmpty(normalized))
                        continue;

                    string repPattern = BuildRepetitionPattern(normalized);
                    string regexText = entry.Mode switch
                    {
                        MatchMode.Word => "^" + repPattern + "$",
                        MatchMode.Prefix => "^" + repPattern,
                        _ => repPattern
                    };

                    try
                    {
                        var regex = new Regex(
                            regexText,
                            RegexOptions.Compiled | RegexOptions.CultureInvariant,
                            RegexTimeout);
                        m_BannedRules.Add(new CompiledBannedRule(entry.Word, entry.Mode, regex));
                    }
                    catch (ArgumentException ex)
                    {
                        onWarning?.Invoke($"Invalid banned word pattern '{entry.Word}': {ex.Message}");
                    }
                }
            }

            if (customRegexes != null)
            {
                foreach (string pattern in customRegexes)
                {
                    if (string.IsNullOrWhiteSpace(pattern))
                        continue;

                    try
                    {
                        var regex = new Regex(
                            pattern,
                            RegexOptions.Compiled | RegexOptions.CultureInvariant | RegexOptions.IgnoreCase,
                            RegexTimeout);
                        m_CustomRegexes.Add(new CompiledCustomRegex(pattern, regex));
                    }
                    catch (ArgumentException ex)
                    {
                        onWarning?.Invoke($"Skipping invalid CustomRegex '{pattern}': {ex.Message}");
                    }
                }
            }
        }

        public static string BuildRepetitionPattern(string normalizedWord)
        {
            if (string.IsNullOrEmpty(normalizedWord))
                return string.Empty;

            var sb = new StringBuilder(normalizedWord.Length * 3);
            int i = 0;
            while (i < normalizedWord.Length)
            {
                char ch = normalizedWord[i];
                int runLength = 1;
                while (i + runLength < normalizedWord.Length && normalizedWord[i + runLength] == ch)
                {
                    runLength++;
                }

                sb.Append(Regex.Escape(ch.ToString()));
                if (runLength == 1)
                    sb.Append('+');
                else
                    sb.Append('{').Append(runLength).Append(",}");

                i += runLength;
            }

            return sb.ToString();
        }

        public FilterResult Evaluate(string rawText)
        {
            var result = new FilterResult();
            if (string.IsNullOrEmpty(rawText))
            {
                result.CensoredText = rawText ?? string.Empty;
                return result;
            }

            List<SignTextNormalizer.NormalizedVariant> variants = m_Normalizer.NormalizeWithVariants(rawText);
            var spans = new List<TextSpan>();

            for (int vIdx = 0; vIdx < variants.Count; vIdx++)
            {
                SignTextNormalizer.NormalizedVariant variant = variants[vIdx];
                string joinedTokens = JoinTokens(variant.Tokens);
                if (!string.IsNullOrEmpty(joinedTokens) && !result.NormalizedVariants.Contains(joinedTokens))
                    result.NormalizedVariants.Add(joinedTokens);

                if (vIdx == 0)
                {
                    foreach (SignTextNormalizer.NormalizedToken t in variant.Tokens)
                        result.NormalizedTokens.Add(t.Text);
                }

                HashSet<int> whitelistedIndices = ComputeWhitelistedTokenIndices(variant.Tokens);

                for (int tIdx = 0; tIdx < variant.Tokens.Count; tIdx++)
                {
                    if (whitelistedIndices.Contains(tIdx))
                        continue;

                    SignTextNormalizer.NormalizedToken token = variant.Tokens[tIdx];
                    foreach (CompiledBannedRule rule in m_BannedRules)
                    {
                        try
                        {
                            Match match = rule.Pattern.Match(token.Text);
                            if (!match.Success)
                                continue;

                            RecordMatch(result, rule.RawWord, rule.Mode.ToString());

                            if (rule.Mode == MatchMode.Contains && match.Length > 0 && match.Index + match.Length <= token.Chars.Count)
                            {
                                int origStart = token.Chars[match.Index].OrigStart;
                                int origEnd = token.Chars[match.Index + match.Length - 1].OrigEnd;
                                spans.Add(new TextSpan(origStart, origEnd));
                            }
                            else
                            {
                                spans.Add(new TextSpan(token.OrigStart, token.OrigEnd));
                            }
                        }
                        catch (RegexMatchTimeoutException)
                        {
                        }
                    }
                }

                foreach (CompiledCustomRegex custom in m_CustomRegexes)
                {
                    try
                    {
                        MatchCollection matches = custom.Pattern.Matches(variant.NormalizedText);
                        foreach (Match m in matches)
                        {
                            if (!m.Success || m.Length == 0 || m.Index + m.Length > variant.NormalizedChars.Count)
                                continue;

                            int origStart = variant.NormalizedChars[m.Index].OrigStart;
                            int origEnd = variant.NormalizedChars[m.Index + m.Length - 1].OrigEnd;

                            if (IsSpanWhitelisted(origStart, origEnd, variant.Tokens, whitelistedIndices))
                                continue;

                            RecordMatch(result, custom.RawPattern, "CustomRegex");
                            spans.Add(new TextSpan(origStart, origEnd));
                        }
                    }
                    catch (RegexMatchTimeoutException)
                    {
                    }
                }
            }

            if (m_BlockLinks || m_BlockIpAddresses)
            {
                EvaluateLinksAndIps(rawText, result, spans);
            }

            if (result.IsMatch && spans.Count > 0)
            {
                result.MatchedRule = string.Join(", ", result.MatchedRules);
                result.CensoredText = ApplyCensorSpans(rawText, spans);
                result.ExceededByteLimit = !IsWithinSignLimits(result.CensoredText);
            }
            else
            {
                result.CensoredText = rawText;
            }

            return result;
        }

        private void EvaluateLinksAndIps(string rawText, FilterResult result, List<TextSpan> spans)
        {
            List<SignTextNormalizer.MappedChar> stripped = SignTextNormalizer.StripTagsAndInvisibleChars(rawText);
            if (stripped.Count == 0)
                return;

            var sb = new StringBuilder(stripped.Count);
            foreach (SignTextNormalizer.MappedChar mc in stripped)
                sb.Append(mc.Ch);

            string cleanText = sb.ToString();

            if (m_BlockLinks)
            {
                try
                {
                    foreach (Match m in LinkRegex.Matches(cleanText))
                    {
                        if (!m.Success || m.Length == 0 || m.Index + m.Length > stripped.Count)
                            continue;

                        if (IsAllowedDomainMatch(m.Value))
                            continue;

                        int origStart = stripped[m.Index].OrigStart;
                        int origEnd = stripped[m.Index + m.Length - 1].OrigEnd;
                        RecordMatch(result, "Link", "Link");
                        spans.Add(new TextSpan(origStart, origEnd));
                    }
                }
                catch (RegexMatchTimeoutException)
                {
                }
            }

            if (m_BlockIpAddresses)
            {
                try
                {
                    foreach (Match m in IpAddressRegex.Matches(cleanText))
                    {
                        if (!m.Success || m.Length == 0 || m.Index + m.Length > stripped.Count)
                            continue;

                        int origStart = stripped[m.Index].OrigStart;
                        int origEnd = stripped[m.Index + m.Length - 1].OrigEnd;
                        RecordMatch(result, "IP Address", "IP");
                        spans.Add(new TextSpan(origStart, origEnd));
                    }
                }
                catch (RegexMatchTimeoutException)
                {
                }
            }
        }

        private bool IsAllowedDomainMatch(string matchedText)
        {
            if (m_AllowedDomains.Count == 0)
                return false;

            string normalized = matchedText.Trim().ToLowerInvariant();
            if (normalized.StartsWith("https://", StringComparison.Ordinal))
                normalized = normalized.Substring(8);
            else if (normalized.StartsWith("http://", StringComparison.Ordinal))
                normalized = normalized.Substring(7);

            normalized = Regex.Replace(normalized, @"\s*(?:\(\.\)|\[\.\]|\[dot\]|\(dot\))\s*", ".");
            normalized = Regex.Replace(normalized, @"\s*\.\s*", ".");

            int slashIdx = normalized.IndexOfAny(new[] { '/', '?', '#' });
            string host = slashIdx >= 0 ? normalized.Substring(0, slashIdx) : normalized;
            int colonIdx = host.IndexOf(':');
            if (colonIdx >= 0)
                host = host.Substring(0, colonIdx);

            foreach (string allowed in m_AllowedDomains)
            {
                if (string.Equals(host, allowed, StringComparison.OrdinalIgnoreCase) ||
                    host.EndsWith("." + allowed, StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }

            return false;
        }

        private static void RecordMatch(FilterResult result, string label, string ruleType)
        {
            if (!result.IsMatch)
            {
                result.IsMatch = true;
                result.MatchedRuleType = ruleType;
            }

            if (!string.IsNullOrEmpty(label) && !result.MatchedRules.Contains(label))
            {
                result.MatchedRules.Add(label);
            }
        }

        public static bool IsWithinSignLimits(string? text)
        {
            if (text == null)
                return true;

            if (Encoding.UTF8.GetByteCount(text) > MaxSignUtf8Bytes)
                return false;

            int newlines = 0;
            foreach (char ch in text)
            {
                if (ch == '\n')
                {
                    newlines++;
                    if (newlines > MaxSignNewlines)
                        return false;
                }
            }

            return true;
        }

        private HashSet<int> ComputeWhitelistedTokenIndices(IReadOnlyList<SignTextNormalizer.NormalizedToken> tokens)
        {
            var exempt = new HashSet<int>();
            for (int i = 0; i < tokens.Count; i++)
            {
                if (m_WhitelistedTokens.Contains(tokens[i].Text))
                    exempt.Add(i);
            }

            foreach (List<string> phrase in m_WhitelistedPhrases)
            {
                if (phrase.Count == 0 || phrase.Count > tokens.Count)
                    continue;

                for (int i = 0; i <= tokens.Count - phrase.Count; i++)
                {
                    bool allMatch = true;
                    for (int j = 0; j < phrase.Count; j++)
                    {
                        if (!string.Equals(tokens[i + j].Text, phrase[j], StringComparison.Ordinal))
                        {
                            allMatch = false;
                            break;
                        }
                    }

                    if (allMatch)
                    {
                        for (int j = 0; j < phrase.Count; j++)
                            exempt.Add(i + j);
                    }
                }
            }

            return exempt;
        }

        private static bool IsSpanWhitelisted(
            int origStart,
            int origEnd,
            IReadOnlyList<SignTextNormalizer.NormalizedToken> tokens,
            HashSet<int> whitelistedIndices)
        {
            if (whitelistedIndices.Count == 0)
                return false;

            foreach (int idx in whitelistedIndices)
            {
                SignTextNormalizer.NormalizedToken token = tokens[idx];
                if (origStart >= token.OrigStart && origEnd <= token.OrigEnd)
                    return true;
            }

            return false;
        }

        private static string ApplyCensorSpans(string rawText, List<TextSpan> rawSpans)
        {
            rawSpans.Sort((a, b) => a.Start != b.Start ? a.Start.CompareTo(b.Start) : a.End.CompareTo(b.End));

            var merged = new List<TextSpan>(rawSpans.Count);
            foreach (TextSpan span in rawSpans)
            {
                int start = Math.Max(0, span.Start);
                int end = Math.Min(rawText.Length - 1, span.End);
                if (start > end)
                    continue;

                if (merged.Count == 0 || start > merged[merged.Count - 1].End + 1)
                {
                    merged.Add(new TextSpan(start, end));
                }
                else
                {
                    TextSpan last = merged[merged.Count - 1];
                    merged[merged.Count - 1] = new TextSpan(last.Start, Math.Max(last.End, end));
                }
            }

            var sb = new StringBuilder(rawText);
            for (int i = merged.Count - 1; i >= 0; i--)
            {
                TextSpan span = merged[i];
                sb.Remove(span.Start, span.End - span.Start + 1);
                sb.Insert(span.Start, "****");
            }

            return sb.ToString();
        }

        private static string JoinTokens(IReadOnlyList<SignTextNormalizer.NormalizedToken> tokens)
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
