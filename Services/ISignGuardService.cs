using System.Collections.Generic;
using System.Threading.Tasks;
using Cysharp.Threading.Tasks;
using OpenMod.API.Commands;
using OpenMod.API.Ioc;
using OpenMod.Unturned.Building.Events;
using OpenMod.Unturned.Users;
using SDG.Unturned;
using SignGuard.OpenMod.Models;

namespace SignGuard.OpenMod.Services
{
    [Service]
    public interface ISignGuardService
    {
        void Initialize(string workingDirectory);
        void Shutdown();

        Task HandleSignModifyingAsync(UnturnedSignModifyingEvent @event);
        (bool Updated, MatchMode Mode) AddOrUpdateBannedWord(string word, MatchMode mode);
        bool RemoveBannedWord(string word);
        (IReadOnlyList<BannedWordEntry> Words, int WhitelistCount, int CustomRegexCount) GetRuleSummary();
        FilterResult TestText(string input);
        bool TryGetTrackedSign(int sessionId, out TrackedSignInfo? info);
        Task<int> RecordStaffSignEditAsync(UnturnedUser? actor, InteractableSign sign, string oldText, string newText);
        UniTask ReplyAsync(ICommandActor actor, string key, object? arguments = null);
    }
}
