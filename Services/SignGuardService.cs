using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Cysharp.Threading.Tasks;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Primitives;
using OpenMod.API.Commands;
using OpenMod.API.Ioc;
using OpenMod.API.Permissions;
using OpenMod.Core.Console;
using OpenMod.Unturned.Building.Events;
using OpenMod.Unturned.Users;
using SDG.Unturned;
using SignGuard.OpenMod.Filtering;
using SignGuard.OpenMod.Models;
using Steamworks;
using UnityEngine;

namespace SignGuard.OpenMod.Services
{
    [PluginServiceImplementation(Lifetime = ServiceLifetime.Singleton)]
    public sealed class SignGuardService : ISignGuardService, IDisposable
    {
        private static readonly Regex StripRichTextRegex = new Regex("</?[^>]+>", RegexOptions.Compiled);

        private readonly IConfiguration m_Configuration;
        private readonly IStringLocalizer m_Localizer;
        private readonly ILogger<SignGuardService> m_Logger;
        private readonly IPermissionChecker m_PermissionChecker;
        private readonly IUnturnedUserDirectory m_UserDirectory;
        private readonly ICommandExecutor m_CommandExecutor;
        private readonly IConsoleActorAccessor m_ConsoleActorAccessor;

        private readonly object m_ConfigLock = new object();

        private SignFilterEngine m_FilterEngine;
        private List<BannedWordEntry> m_BannedWords = new List<BannedWordEntry>();
        private List<string> m_Whitelist = new List<string>();
        private List<string> m_CustomRegex = new List<string>();
        private List<LeetMappingEntry> m_LeetMap = SignTextNormalizer.CreateDefaultLeetMap();
        private List<string> m_IgnoredSigns = new List<string>();
        private List<string> m_AllowedDomains = new List<string>();

        private string m_WorkingDirectory = string.Empty;
        private SignSessionRegistry? m_SessionRegistry;
        private SignAuditLogger? m_AuditLogger;
        private ViolationService? m_ViolationService;
        private DiscordWebhookService? m_WebhookService;
        private IDisposable? m_ReloadSubscription;

        public SignGuardService(
            IConfiguration configuration,
            IStringLocalizer localizer,
            ILogger<SignGuardService> logger,
            IPermissionChecker permissionChecker,
            IUnturnedUserDirectory userDirectory,
            ICommandExecutor commandExecutor,
            IConsoleActorAccessor consoleActorAccessor)
        {
            m_Configuration = configuration;
            m_Localizer = localizer;
            m_Logger = logger;
            m_PermissionChecker = permissionChecker;
            m_UserDirectory = userDirectory;
            m_CommandExecutor = commandExecutor;
            m_ConsoleActorAccessor = consoleActorAccessor;

            m_FilterEngine = new SignFilterEngine(null, null, null);
        }

        public void Initialize(string workingDirectory)
        {
            m_WorkingDirectory = workingDirectory;

            Shutdown();

            m_SessionRegistry = new SignSessionRegistry(
                Path.Combine(workingDirectory, "signtp-signs.json"),
                msg => m_Logger.LogError("{Message}", msg));

            m_AuditLogger = new SignAuditLogger(
                Path.Combine(workingDirectory, "signguard-logs.json"),
                msg => m_Logger.LogError("{Message}", msg));

            m_ViolationService = new ViolationService(
                Path.Combine(workingDirectory, "violations.json"),
                msg => m_Logger.LogError("{Message}", msg));

            m_WebhookService = new DiscordWebhookService(
                msg => m_Logger.LogWarning("{Message}", msg));

            ReloadRulesFromConfig();
            m_ReloadSubscription = ChangeToken.OnChange(m_Configuration.GetReloadToken, ReloadRulesFromConfig);
        }

        public void Shutdown()
        {
            m_ReloadSubscription?.Dispose();
            m_ReloadSubscription = null;

            m_WebhookService?.Dispose();
            m_WebhookService = null;

            m_AuditLogger?.Dispose();
            m_AuditLogger = null;

            m_ViolationService?.Dispose();
            m_ViolationService = null;

            m_SessionRegistry?.Dispose();
            m_SessionRegistry = null;
        }

        public void Dispose() => Shutdown();

        private void ReloadRulesFromConfig()
        {
            lock (m_ConfigLock)
            {
                m_BannedWords = ReadBannedWords();
                m_Whitelist = m_Configuration.GetSection("whitelist").Get<List<string>>() ?? new List<string>();
                m_CustomRegex = m_Configuration.GetSection("customRegex").Get<List<string>>() ?? new List<string>();
                m_LeetMap = m_Configuration.GetSection("leetMap").Get<List<LeetMappingEntry>>() ?? new List<LeetMappingEntry>();
                if (m_LeetMap.Count == 0)
                    m_LeetMap = SignTextNormalizer.CreateDefaultLeetMap();

                m_IgnoredSigns = m_Configuration.GetSection("ignoredSigns").Get<List<string>>() ?? new List<string>();
                m_AllowedDomains = m_Configuration.GetSection("allowedDomains").Get<List<string>>() ?? new List<string>();

                RebuildEngineLocked();
            }
        }

        private List<BannedWordEntry> ReadBannedWords()
        {
            var result = new List<BannedWordEntry>();
            IConfigurationSection section = m_Configuration.GetSection("bannedWords");
            foreach (IConfigurationSection child in section.GetChildren())
            {
                string? word = child.GetValue<string>("word");
                if (string.IsNullOrWhiteSpace(word))
                    continue;

                string? modeStr = child.GetValue<string>("mode");
                if (!Enum.TryParse(modeStr, ignoreCase: true, out MatchMode mode))
                    mode = MatchMode.Word;

                result.Add(new BannedWordEntry(word, mode));
            }
            return result;
        }

        private void RebuildEngineLocked()
        {
            bool blockLinks = m_Configuration.GetValue("blockLinks", true);
            bool blockIpAddresses = m_Configuration.GetValue("blockIpAddresses", true);
            m_FilterEngine = new SignFilterEngine(
                m_BannedWords,
                m_Whitelist,
                m_CustomRegex,
                m_LeetMap,
                warning => m_Logger.LogWarning("{Warning}", warning),
                blockLinks,
                blockIpAddresses,
                m_AllowedDomains);
        }

        public async Task HandleSignModifyingAsync(UnturnedSignModifyingEvent @event)
        {
            if (@event.IsCancelled || @event.Instigator == null)
                return;

            if (@event.Buildable.Interactable is not InteractableSign sign)
                return;

            string oldText = sign.text ?? string.Empty;
            string submittedText = @event.Text ?? string.Empty;
            ulong ownerSteamId = sign.owner.m_SteamID;
            Vector3 position = sign.transform.position;

            ushort itemId = 0;
            Guid itemGuid = Guid.Empty;
            uint instanceId = (uint)sign.GetInstanceID();
            ExtractBarricadeInfo(@event.Buildable.BarricadeDrop, ref itemId, ref itemGuid, ref instanceId);

            List<string> ignoredSnapshot;
            SignFilterEngine engineSnapshot;
            lock (m_ConfigLock)
            {
                ignoredSnapshot = m_IgnoredSigns;
                engineSnapshot = m_FilterEngine;
            }

            if (IsIgnoredSign(ignoredSnapshot, itemId, itemGuid))
                return;

            CSteamID instigatorId = @event.Instigator.SteamId;
            UnturnedUser? user = m_UserDirectory.FindUser(instigatorId);
            string playerName = user?.DisplayName
                ?? (!string.IsNullOrEmpty(@event.Instigator.SteamPlayer?.playerID?.characterName)
                    ? @event.Instigator.SteamPlayer!.playerID.characterName
                    : instigatorId.m_SteamID.ToString());

            bool hasBypass = user != null && await m_PermissionChecker.CheckPermissionAsync(user, "signguard.bypass") == PermissionGrantResult.Grant;
            bool hasIgnoreLog = user != null && await m_PermissionChecker.CheckPermissionAsync(user, "signguard.ignorelog") == PermissionGrantResult.Grant;

            TrackedSignInfo tracked = m_SessionRegistry != null
                ? m_SessionRegistry.RegisterOrUpdate(
                    instanceId, position.x, position.y, position.z, ownerSteamId, playerName, instigatorId.m_SteamID, sign)
                : new TrackedSignInfo { SessionId = 0 };

            bool filterEnabled = m_Configuration.GetValue("filterEnabled", true);
            string actionStr = m_Configuration.GetValue<string>("action") ?? "Censor";
            if (!Enum.TryParse(actionStr, ignoreCase: true, out FilterAction configuredAction))
                configuredAction = FilterAction.Censor;

            string actionTaken = "Logged";
            string appliedText = submittedText;
            string matchedRule = string.Empty;
            string matchedRuleType = string.Empty;

            if (filterEnabled && !hasBypass)
            {
                FilterResult result = engineSnapshot.Evaluate(submittedText);
                if (result.IsMatch)
                {
                    matchedRule = result.MatchedRule;
                    matchedRuleType = result.MatchedRuleType;

                    switch (configuredAction)
                    {
                        case FilterAction.Censor:
                            if (!result.ExceededByteLimit && sign.isTextValid(result.CensoredText))
                            {
                                @event.Text = result.CensoredText;
                                appliedText = result.CensoredText;
                                actionTaken = "Censor";
                                SendUserMessage(user, "signs:censored", new { Matched = matchedRule });
                            }
                            else
                            {
                                @event.IsCancelled = true;
                                appliedText = oldText;
                                actionTaken = "Block";
                                SendUserMessage(user, "signs:blocked", new { Matched = matchedRule });
                            }
                            break;

                        case FilterAction.Clear:
                            @event.Text = string.Empty;
                            appliedText = string.Empty;
                            actionTaken = "Clear";
                            SendUserMessage(user, "signs:cleared", new { Matched = matchedRule });
                            break;

                        default:
                            @event.IsCancelled = true;
                            appliedText = oldText;
                            actionTaken = "Block";
                            SendUserMessage(user, "signs:blocked", new { Matched = matchedRule });
                            break;
                    }

                    TriggerPunishmentIfReached(instigatorId, playerName);
                }
            }

            if (!hasIgnoreLog)
            {
                DispatchAudit(tracked.SessionId, playerName, instigatorId.m_SteamID, ownerSteamId, itemId, itemGuid,
                    position, oldText, submittedText, appliedText, actionTaken, matchedRule, matchedRuleType);
            }
        }

        private void TriggerPunishmentIfReached(CSteamID instigator, string playerName)
        {
            if (!m_Configuration.GetValue("enablePunishment", false) || m_ViolationService == null)
                return;

            string? template = m_Configuration.GetValue<string>("punishmentCommand");
            if (string.IsNullOrWhiteSpace(template))
                return;

            int threshold = Math.Max(1, m_Configuration.GetValue("punishmentThreshold", 3));
            string steamId = instigator.m_SteamID.ToString();
            int count = m_ViolationService.RecordViolation(steamId);

            if (count < threshold)
                return;

            string commandLine = template!
                .Replace("{player}", playerName)
                .Replace("{steamid}", steamId)
                .Replace("{count}", count.ToString());

            if (m_Configuration.GetValue("resetViolationsOnPunishment", true))
                m_ViolationService.ResetViolations(steamId);

            ExecuteConsoleCommandAsync(commandLine).Forget();
        }

        private async UniTaskVoid ExecuteConsoleCommandAsync(string commandLine)
        {
            await UniTask.Yield();
            await UniTask.SwitchToMainThread();

            try
            {
                string[] args = SplitCommandLine(commandLine);
                if (args.Length > 0)
                    await m_CommandExecutor.ExecuteAsync(m_ConsoleActorAccessor.Actor, args, string.Empty);
            }
            catch (Exception ex)
            {
                m_Logger.LogError(ex, "Failed to execute punishment command '{Command}'", commandLine);
            }
        }

        public (bool Updated, MatchMode Mode) AddOrUpdateBannedWord(string word, MatchMode mode)
        {
            lock (m_ConfigLock)
            {
                int idx = FindBannedWordIndexLocked(word);
                bool updated = idx >= 0;
                if (updated)
                {
                    m_BannedWords[idx].Word = word;
                    m_BannedWords[idx].Mode = mode;
                }
                else
                {
                    m_BannedWords.Add(new BannedWordEntry(word, mode));
                }

                RebuildEngineLocked();
                PersistBannedWordsYamlLocked();
                return (updated, mode);
            }
        }

        public bool RemoveBannedWord(string word)
        {
            lock (m_ConfigLock)
            {
                int idx = FindBannedWordIndexLocked(word);
                if (idx < 0)
                    return false;

                m_BannedWords.RemoveAt(idx);
                RebuildEngineLocked();
                PersistBannedWordsYamlLocked();
                return true;
            }
        }

        private int FindBannedWordIndexLocked(string word)
        {
            var normalizer = new SignTextNormalizer(m_LeetMap);
            string normalizedTarget = normalizer.NormalizeRuleTerm(word);

            for (int i = 0; i < m_BannedWords.Count; i++)
            {
                BannedWordEntry entry = m_BannedWords[i];
                if (string.Equals(entry.Word, word, StringComparison.OrdinalIgnoreCase) ||
                    (!string.IsNullOrEmpty(normalizedTarget) &&
                     string.Equals(normalizer.NormalizeRuleTerm(entry.Word), normalizedTarget, StringComparison.Ordinal)))
                {
                    return i;
                }
            }

            return -1;
        }

        public (IReadOnlyList<BannedWordEntry> Words, int WhitelistCount, int CustomRegexCount) GetRuleSummary()
        {
            lock (m_ConfigLock)
            {
                return (new List<BannedWordEntry>(m_BannedWords), m_Whitelist.Count, m_CustomRegex.Count);
            }
        }

        public FilterResult TestText(string input)
        {
            SignFilterEngine snapshot;
            lock (m_ConfigLock)
            {
                snapshot = m_FilterEngine;
            }
            return snapshot.Evaluate(input);
        }

        public bool TryGetTrackedSign(int sessionId, out TrackedSignInfo? info)
        {
            info = null;
            return m_SessionRegistry != null && m_SessionRegistry.TryGetBySessionId(sessionId, out info);
        }

        public async Task<int> RecordStaffSignEditAsync(UnturnedUser? actor, InteractableSign sign, string oldText, string newText)
        {
            Vector3 position = sign.transform.position;
            ulong ownerSteamId = sign.owner.m_SteamID;
            ushort itemId = 0;
            Guid itemGuid = Guid.Empty;
            uint instanceId = (uint)sign.GetInstanceID();
            ExtractBarricadeInfo(BarricadeManager.FindBarricadeByRootTransform(sign.transform), ref itemId, ref itemGuid, ref instanceId);

            string editorName = actor?.DisplayName ?? "Console";
            ulong editorSteamId = actor != null ? actor.SteamId.m_SteamID : 0UL;

            TrackedSignInfo tracked = m_SessionRegistry != null
                ? m_SessionRegistry.RegisterOrUpdate(
                    instanceId, position.x, position.y, position.z, ownerSteamId, editorName, editorSteamId, sign)
                : new TrackedSignInfo { SessionId = 0 };

            bool hasIgnoreLog = actor != null && await m_PermissionChecker.CheckPermissionAsync(actor, "signguard.ignorelog") == PermissionGrantResult.Grant;
            if (!hasIgnoreLog)
            {
                DispatchAudit(tracked.SessionId, editorName, editorSteamId, ownerSteamId, itemId, itemGuid,
                    position, oldText ?? string.Empty, newText ?? string.Empty, newText ?? string.Empty,
                    "StaffEdit", string.Empty, string.Empty);
            }

            return tracked.SessionId;
        }

        public async UniTask ReplyAsync(ICommandActor actor, string key, object? arguments = null)
        {
            string message = arguments == null ? m_Localizer[key] : m_Localizer[key, arguments];

            if (actor is UnturnedUser user && user.Player?.Player != null)
            {
                await UniTask.SwitchToMainThread();
                SendRawUserMessage(user, message);
                return;
            }

            string plain = StripRichTextRegex.Replace(message, string.Empty);
            await actor.PrintMessageAsync(plain);
        }

        private static void ExtractBarricadeInfo(BarricadeDrop? drop, ref ushort itemId, ref Guid itemGuid, ref uint instanceId)
        {
            if (drop == null)
                return;

            instanceId = drop.instanceID;
            if (drop.asset != null)
            {
                itemId = drop.asset.id;
                itemGuid = drop.asset.GUID;
            }
        }

        private void DispatchAudit(
            int sessionId,
            string playerName,
            ulong steamId,
            ulong ownerSteamId,
            ushort itemId,
            Guid itemGuid,
            Vector3 position,
            string oldText,
            string newText,
            string appliedText,
            string actionTaken,
            string matchedRule,
            string matchedRuleType)
        {
            string ownerName = ResolveOwnerName(ownerSteamId);
            var entry = new SignLogEntry
            {
                TimestampUtc = DateTime.UtcNow.ToString("o"),
                SignSessionId = sessionId,
                PlayerName = playerName,
                SteamId = steamId.ToString(),
                OwnerName = ownerName,
                OwnerSteamId = ownerSteamId.ToString(),
                SignItemId = itemId,
                SignItemGuid = itemGuid == Guid.Empty ? string.Empty : itemGuid.ToString("D"),
                PositionX = position.x,
                PositionY = position.y,
                PositionZ = position.z,
                OldText = oldText,
                NewText = newText,
                AppliedText = appliedText,
                ActionTaken = actionTaken,
                MatchedRule = matchedRule,
                MatchedRuleType = matchedRuleType
            };

            if (m_Configuration.GetValue("logToFile", true))
                m_AuditLogger?.Enqueue(entry);

            string? webhookUrl = m_Configuration.GetValue<string>("webhookUrl");
            if (m_Configuration.GetValue("enableWebhook", false) && !string.IsNullOrWhiteSpace(webhookUrl))
                m_WebhookService?.SendSignEvent(webhookUrl!, entry);

            if (m_Configuration.GetValue("debugMode", false))
            {
                m_Logger.LogInformation(
                    "#{SessionId} {PlayerName} ({SteamId}) [{Action}] at ({X:F1}, {Y:F1}, {Z:F1}): \"{Text}\"",
                    sessionId, playerName, steamId, actionTaken, position.x, position.y, position.z, newText);
            }
        }

        private string ResolveOwnerName(ulong ownerSteamId)
        {
            if (ownerSteamId == 0)
                return string.Empty;

            UnturnedUser? owner = m_UserDirectory.FindUser(new CSteamID(ownerSteamId));
            return owner?.DisplayName ?? string.Empty;
        }

        private void PersistBannedWordsYamlLocked()
        {
            if (string.IsNullOrEmpty(m_WorkingDirectory))
                return;

            string configPath = Path.Combine(m_WorkingDirectory, "config.yaml");
            if (!File.Exists(configPath))
                return;

            try
            {
                string[] lines = File.ReadAllLines(configPath, Encoding.UTF8);
                var output = new List<string>(lines.Length + m_BannedWords.Count * 2);
                bool replaced = false;

                for (int i = 0; i < lines.Length; i++)
                {
                    string line = lines[i];
                    if (!replaced && line.TrimStart().StartsWith("bannedWords:", StringComparison.Ordinal))
                    {
                        AppendBannedWordsBlock(output);
                        replaced = true;

                        int j = i + 1;
                        while (j < lines.Length)
                        {
                            string next = lines[j];
                            if (next.Length > 0 && !char.IsWhiteSpace(next[0]) && next[0] != '#' && next.IndexOf(':') > 0)
                                break;
                            j++;
                        }
                        if (j < lines.Length && j > i + 1 && string.IsNullOrWhiteSpace(lines[j - 1]))
                            output.Add(string.Empty);
                        i = j - 1;
                        continue;
                    }

                    output.Add(line);
                }

                if (!replaced)
                    AppendBannedWordsBlock(output);

                string tempPath = configPath + ".tmp";
                File.WriteAllLines(tempPath, output, new UTF8Encoding(false));
                File.Copy(configPath, configPath + ".bak", overwrite: true);
                File.Replace(tempPath, configPath, configPath + ".bak", ignoreMetadataErrors: true);
            }
            catch (Exception ex)
            {
                m_Logger.LogError(ex, "Failed to update bannedWords in config.yaml");
            }
        }

        private void AppendBannedWordsBlock(List<string> output)
        {
            if (m_BannedWords.Count == 0)
            {
                output.Add("bannedWords: []");
                return;
            }

            output.Add("bannedWords:");
            foreach (BannedWordEntry entry in m_BannedWords)
            {
                string escaped = entry.Word.Replace("\\", "\\\\").Replace("\"", "\\\"");
                output.Add($"  - word: \"{escaped}\"");
                output.Add($"    mode: {entry.Mode}");
            }
        }

        private void SendUserMessage(UnturnedUser? user, string key, object? arguments = null)
        {
            if (user?.Player?.Player == null)
                return;

            string message = arguments == null ? m_Localizer[key] : m_Localizer[key, arguments];
            SendRawUserMessage(user, message);
        }

        private void SendRawUserMessage(UnturnedUser user, string message)
        {
            string? iconUrl = m_Configuration.GetValue<string>("chatIconUrl");
            string? normalizedIcon = string.IsNullOrWhiteSpace(iconUrl) ? null : iconUrl!.Trim();
            ChatManager.serverSendMessage(message, Color.white, null, user.Player.SteamPlayer, EChatMode.SAY, normalizedIcon, true);
        }

        private static bool IsIgnoredSign(List<string> ignoredSigns, ushort itemId, Guid itemGuid)
        {
            if (ignoredSigns.Count == 0)
                return false;

            string idStr = itemId.ToString();
            string guidD = itemGuid == Guid.Empty ? string.Empty : itemGuid.ToString("D");
            string guidN = itemGuid == Guid.Empty ? string.Empty : itemGuid.ToString("N");

            foreach (string raw in ignoredSigns)
            {
                if (string.IsNullOrWhiteSpace(raw))
                    continue;

                string entry = raw.Trim();
                if (string.Equals(entry, idStr, StringComparison.OrdinalIgnoreCase))
                    return true;

                if (!string.IsNullOrEmpty(guidD) &&
                    (string.Equals(entry, guidD, StringComparison.OrdinalIgnoreCase) ||
                     string.Equals(entry, guidN, StringComparison.OrdinalIgnoreCase)))
                {
                    return true;
                }
            }

            return false;
        }

        private static string[] SplitCommandLine(string commandLine)
        {
            var args = new List<string>();
            var current = new StringBuilder();
            bool inQuotes = false;

            foreach (char ch in commandLine)
            {
                if (ch == '"')
                {
                    inQuotes = !inQuotes;
                    continue;
                }

                if (char.IsWhiteSpace(ch) && !inQuotes)
                {
                    if (current.Length > 0)
                    {
                        args.Add(current.ToString());
                        current.Clear();
                    }
                    continue;
                }

                current.Append(ch);
            }

            if (current.Length > 0)
                args.Add(current.ToString());

            return args.ToArray();
        }
    }
}
