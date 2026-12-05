using System;
using System.Collections.Generic;
using Newtonsoft.Json;
using SDG.Unturned;

namespace SignGuard.OpenMod.Models
{
    public sealed class FilterResult
    {
        public bool IsMatch { get; set; }
        public string MatchedRule { get; set; } = string.Empty;
        public string MatchedRuleType { get; set; } = string.Empty;
        public List<string> MatchedRules { get; set; } = new List<string>();
        public string CensoredText { get; set; } = string.Empty;
        public bool ExceededByteLimit { get; set; }
        public List<string> NormalizedVariants { get; set; } = new List<string>();
        public List<string> NormalizedTokens { get; set; } = new List<string>();
    }

    [Serializable]
    public class SignLogEntry
    {
        public string TimestampUtc { get; set; } = string.Empty;
        public int SignSessionId { get; set; }
        public string PlayerName { get; set; } = string.Empty;
        public string SteamId { get; set; } = string.Empty;
        public string OwnerName { get; set; } = string.Empty;
        public string OwnerSteamId { get; set; } = string.Empty;
        public ushort SignItemId { get; set; }
        public string SignItemGuid { get; set; } = string.Empty;
        public float PositionX { get; set; }
        public float PositionY { get; set; }
        public float PositionZ { get; set; }
        public string OldText { get; set; } = string.Empty;
        public string NewText { get; set; } = string.Empty;
        public string AppliedText { get; set; } = string.Empty;
        public string ActionTaken { get; set; } = "Logged";
        public string MatchedRule { get; set; } = string.Empty;
        public string MatchedRuleType { get; set; } = string.Empty;
    }

    [Serializable]
    public sealed class TrackedSignInfo
    {
        public int SessionId { get; set; }
        public uint InstanceId { get; set; }
        public float X { get; set; }
        public float Y { get; set; }
        public float Z { get; set; }
        public ulong OwnerSteamId { get; set; }
        public string LastEditorName { get; set; } = string.Empty;
        public ulong LastEditorSteamId { get; set; }
        public DateTime UpdatedAtUtc { get; set; }

        [JsonIgnore]
        public WeakReference<InteractableSign>? SignRef { get; set; }
    }

    [Serializable]
    public sealed class SignRegistryData
    {
        public int NextId { get; set; } = 1;
        public List<TrackedSignInfo> Signs { get; set; } = new List<TrackedSignInfo>();
    }
}
