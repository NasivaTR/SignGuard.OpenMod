using System;
using Cysharp.Threading.Tasks;
using OpenMod.Core.Commands;
using OpenMod.Unturned.Commands;
using OpenMod.Unturned.Users;
using SignGuard.OpenMod.Models;
using SignGuard.OpenMod.Services;
using UnityEngine;

namespace SignGuard.OpenMod.Commands
{
    [Command("signtp")]
    [CommandDescription("Teleport to a sign logged during the current session or persisted history.")]
    [CommandSyntax("<id>")]
    [CommandActor(typeof(UnturnedUser))]
    public class CommandSignTp : UnturnedCommand
    {
        private readonly ISignGuardService m_SignGuardService;

        public CommandSignTp(
            ISignGuardService signGuardService,
            IServiceProvider serviceProvider) : base(serviceProvider)
        {
            m_SignGuardService = signGuardService;
        }

        protected override async UniTask OnExecuteAsync()
        {
            var user = (UnturnedUser)Context.Actor;
            if (Context.Parameters.Length < 1)
            {
                await m_SignGuardService.ReplyAsync(user, "commands:signtp:usage");
                return;
            }

            string rawId = Context.Parameters[0].Trim().TrimStart('#');
            if (!int.TryParse(rawId, out int sessionId) || sessionId <= 0)
            {
                await m_SignGuardService.ReplyAsync(user, "commands:signtp:usage");
                return;
            }

            if (!m_SignGuardService.TryGetTrackedSign(sessionId, out TrackedSignInfo? info) || info == null)
            {
                await m_SignGuardService.ReplyAsync(user, "commands:signtp:not_found", new { Id = sessionId });
                return;
            }

            await UniTask.SwitchToMainThread();
            if (user.Player?.Player != null)
            {
                float yaw = user.Player.Player.transform.eulerAngles.y;
                user.Player.Player.teleportToLocationUnsafe(new Vector3(info.X, info.Y, info.Z), yaw);
            }

            await m_SignGuardService.ReplyAsync(user, "commands:signtp:success", new
            {
                Id = info.SessionId,
                info.X,
                info.Y,
                info.Z
            });
        }
    }
}
