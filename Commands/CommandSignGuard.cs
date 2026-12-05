using System;
using System.Collections.Generic;
using Cysharp.Threading.Tasks;
using OpenMod.Core.Commands;
using OpenMod.Unturned.Commands;
using SignGuard.OpenMod.Models;
using SignGuard.OpenMod.Services;

namespace SignGuard.OpenMod.Commands
{
    [Command("signguard")]
    [CommandDescription("Manage SignGuard banned words and test normalization.")]
    [CommandSyntax("<add|remove|list|test> [args]")]
    public class CommandSignGuard : UnturnedCommand
    {
        private readonly ISignGuardService m_SignGuardService;

        public CommandSignGuard(
            ISignGuardService signGuardService,
            IServiceProvider serviceProvider) : base(serviceProvider)
        {
            m_SignGuardService = signGuardService;
        }

        protected override async UniTask OnExecuteAsync()
        {
            if (Context.Parameters.Length == 0)
            {
                await m_SignGuardService.ReplyAsync(Context.Actor, "commands:signguard:usage");
                return;
            }

            string sub = Context.Parameters[0].ToLowerInvariant();
            switch (sub)
            {
                case "add":
                    await HandleAddAsync();
                    break;
                case "remove":
                    await HandleRemoveAsync();
                    break;
                case "list":
                    await HandleListAsync();
                    break;
                case "test":
                    await HandleTestAsync();
                    break;
                default:
                    await m_SignGuardService.ReplyAsync(Context.Actor, "commands:signguard:usage");
                    break;
            }
        }

        private async UniTask HandleAddAsync()
        {
            if (Context.Parameters.Length < 2 || string.IsNullOrWhiteSpace(Context.Parameters[1]))
            {
                await m_SignGuardService.ReplyAsync(Context.Actor, "commands:signguard:add_usage");
                return;
            }

            string word = Context.Parameters[1].Trim();
            MatchMode mode = MatchMode.Word;

            if (Context.Parameters.Length >= 3 && !Enum.TryParse(Context.Parameters[2], ignoreCase: true, out mode))
            {
                await m_SignGuardService.ReplyAsync(Context.Actor, "commands:signguard:invalid_mode", new { Mode = Context.Parameters[2] });
                return;
            }

            (bool updated, MatchMode savedMode) = m_SignGuardService.AddOrUpdateBannedWord(word, mode);
            string key = updated ? "commands:signguard:add_updated" : "commands:signguard:add_success";
            await m_SignGuardService.ReplyAsync(Context.Actor, key, new { Word = word, Mode = savedMode });
        }

        private async UniTask HandleRemoveAsync()
        {
            if (Context.Parameters.Length < 2 || string.IsNullOrWhiteSpace(Context.Parameters[1]))
            {
                await m_SignGuardService.ReplyAsync(Context.Actor, "commands:signguard:remove_usage");
                return;
            }

            string word = Context.Parameters[1].Trim();
            bool removed = m_SignGuardService.RemoveBannedWord(word);
            string key = removed ? "commands:signguard:remove_success" : "commands:signguard:remove_not_found";
            await m_SignGuardService.ReplyAsync(Context.Actor, key, new { Word = word });
        }

        private async UniTask HandleListAsync()
        {
            (IReadOnlyList<BannedWordEntry> words, int whitelistCount, int customRegexCount) = m_SignGuardService.GetRuleSummary();
            if (words.Count == 0)
            {
                await m_SignGuardService.ReplyAsync(Context.Actor, "commands:signguard:list_empty",
                    new { WhitelistCount = whitelistCount, RegexCount = customRegexCount });
                return;
            }

            var items = new List<string>(words.Count);
            foreach (BannedWordEntry entry in words)
            {
                if (!string.IsNullOrWhiteSpace(entry.Word))
                    items.Add($"{entry.Word} ({entry.Mode})");
            }

            await m_SignGuardService.ReplyAsync(Context.Actor, "commands:signguard:list_header", new
            {
                Count = items.Count,
                WhitelistCount = whitelistCount,
                RegexCount = customRegexCount,
                Words = string.Join(", ", items)
            });
        }

        private async UniTask HandleTestAsync()
        {
            if (Context.Parameters.Length < 2)
            {
                await m_SignGuardService.ReplyAsync(Context.Actor, "commands:signguard:test_usage");
                return;
            }

            var parts = new string[Context.Parameters.Length - 1];
            for (int i = 1; i < Context.Parameters.Length; i++)
                parts[i - 1] = Context.Parameters[i];

            string input = string.Join(" ", parts);
            FilterResult result = m_SignGuardService.TestText(input);
            string normalizedDisplay = result.NormalizedVariants.Count > 0
                ? string.Join(" | ", result.NormalizedVariants)
                : string.Empty;

            if (result.IsMatch)
            {
                await m_SignGuardService.ReplyAsync(Context.Actor, "commands:signguard:test_match", new
                {
                    Rule = result.MatchedRule,
                    RuleType = result.MatchedRuleType,
                    Normalized = normalizedDisplay
                });
            }
            else
            {
                await m_SignGuardService.ReplyAsync(Context.Actor, "commands:signguard:test_clean", new { Normalized = normalizedDisplay });
            }
        }
    }
}
