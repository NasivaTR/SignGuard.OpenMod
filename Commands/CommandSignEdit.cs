using System;
using Cysharp.Threading.Tasks;
using OpenMod.Core.Commands;
using OpenMod.Unturned.Commands;
using OpenMod.Unturned.Users;
using SDG.Unturned;
using SignGuard.OpenMod.Models;
using SignGuard.OpenMod.Services;
using UnityEngine;

namespace SignGuard.OpenMod.Commands
{
    [Command("signedit")]
    [CommandDescription("Edit the text of the sign you are looking at or by session #id.")]
    [CommandSyntax("[#id] <text>")]
    public class CommandSignEdit : UnturnedCommand
    {
        private const float MaxRaycastDistance = 15f;

        private readonly ISignGuardService m_SignGuardService;

        public CommandSignEdit(
            ISignGuardService signGuardService,
            IServiceProvider serviceProvider) : base(serviceProvider)
        {
            m_SignGuardService = signGuardService;
        }

        protected override async UniTask OnExecuteAsync()
        {
            if (Context.Parameters.Length == 0)
            {
                await m_SignGuardService.ReplyAsync(Context.Actor, "commands:signedit:usage");
                return;
            }

            await UniTask.SwitchToMainThread();

            InteractableSign? targetSign = null;
            int textStartIndex = 0;

            if (Context.Parameters[0].StartsWith("#", StringComparison.Ordinal) &&
                int.TryParse(Context.Parameters[0].Substring(1), out int sessionId) &&
                sessionId > 0)
            {
                textStartIndex = 1;
                if (Context.Parameters.Length < 2)
                {
                    await m_SignGuardService.ReplyAsync(Context.Actor, "commands:signedit:usage");
                    return;
                }

                if (m_SignGuardService.TryGetTrackedSign(sessionId, out TrackedSignInfo? info) && info != null)
                {
                    // The game reuses barricade objects, so a cached sign counts only while it is still the same barricade.
                    if (info.SignRef != null && info.SignRef.TryGetTarget(out InteractableSign? cachedSign) && cachedSign != null
                        && BarricadeManager.FindBarricadeByRootTransform(cachedSign.transform)?.instanceID == info.InstanceId)
                    {
                        targetSign = cachedSign;
                    }
                    else
                    {
                        // Otherwise only a sign standing where the logged one stood, nearest first.
                        var logged = new Vector3(info.X, info.Y, info.Z);
                        float best = 0.25f;
                        foreach (Collider col in Physics.OverlapSphere(logged, 1.5f, RayMasks.BARRICADE))
                        {
                            InteractableSign? found = col.GetComponentInParent<InteractableSign>();
                            if (found == null)
                                continue;

                            float distance = (found.transform.position - logged).sqrMagnitude;
                            if (distance <= best)
                            {
                                best = distance;
                                targetSign = found;
                            }
                        }
                    }
                }
            }
            else if (Context.Actor is UnturnedUser user && user.Player?.Player?.look?.aim != null)
            {
                Transform aim = user.Player.Player.look.aim;
                int mask = RayMasks.BARRICADE | RayMasks.STRUCTURE | RayMasks.LARGE | RayMasks.MEDIUM | RayMasks.GROUND;
                if (Physics.Raycast(aim.position, aim.forward, out RaycastHit hit, MaxRaycastDistance, mask) &&
                    hit.transform != null)
                {
                    targetSign = hit.transform.GetComponentInParent<InteractableSign>();
                }
            }

            if (targetSign == null)
            {
                await m_SignGuardService.ReplyAsync(Context.Actor, "commands:signedit:no_target");
                return;
            }

            var parts = new string[Context.Parameters.Length - textStartIndex];
            for (int i = textStartIndex; i < Context.Parameters.Length; i++)
                parts[i - textStartIndex] = Context.Parameters[i];

            string rawText = string.Join(" ", parts);
            string finalText = rawText == "\"\"" ? string.Empty : rawText.Replace("\\n", "\n");
            string oldText = targetSign.text ?? string.Empty;

            if (!BarricadeManager.ServerSetSignText(targetSign, finalText))
            {
                await m_SignGuardService.ReplyAsync(Context.Actor, "commands:signedit:invalid_text");
                return;
            }

            int id = await m_SignGuardService.RecordStaffSignEditAsync(Context.Actor as UnturnedUser, targetSign, oldText, finalText);
            await m_SignGuardService.ReplyAsync(Context.Actor, "commands:signedit:success", new { Id = id });
        }
    }
}
