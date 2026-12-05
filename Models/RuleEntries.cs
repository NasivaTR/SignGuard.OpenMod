using System;

namespace SignGuard.OpenMod.Models
{
    [Serializable]
    public class BannedWordEntry
    {
        public string Word { get; set; } = string.Empty;
        public MatchMode Mode { get; set; } = MatchMode.Word;

        public BannedWordEntry()
        {
        }

        public BannedWordEntry(string word, MatchMode mode = MatchMode.Word)
        {
            Word = word ?? string.Empty;
            Mode = mode;
        }
    }

    [Serializable]
    public class LeetMappingEntry
    {
        public string From { get; set; } = string.Empty;
        public string To { get; set; } = string.Empty;

        public LeetMappingEntry()
        {
        }

        public LeetMappingEntry(string from, string to)
        {
            From = from ?? string.Empty;
            To = to ?? string.Empty;
        }
    }
}
