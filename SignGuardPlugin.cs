using System;
using Cysharp.Threading.Tasks;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using OpenMod.API.Permissions;
using OpenMod.API.Plugins;
using OpenMod.Unturned.Plugins;
using SignGuard.OpenMod.Services;

[assembly: PluginMetadata("SignGuard.OpenMod", DisplayName = "SignGuard", Author = "Nasiva")]

namespace SignGuard.OpenMod
{
    public class SignGuardPlugin : OpenModUnturnedPlugin
    {
        private readonly IConfiguration m_Configuration;
        private readonly ILogger<SignGuardPlugin> m_Logger;
        private readonly IPermissionRegistry m_PermissionRegistry;
        private readonly ISignGuardService m_SignGuardService;

        public SignGuardPlugin(
            IConfiguration configuration,
            ILogger<SignGuardPlugin> logger,
            IPermissionRegistry permissionRegistry,
            ISignGuardService signGuardService,
            IServiceProvider serviceProvider) : base(serviceProvider)
        {
            m_Configuration = configuration;
            m_Logger = logger;
            m_PermissionRegistry = permissionRegistry;
            m_SignGuardService = signGuardService;
        }

        protected override UniTask OnLoadAsync()
        {
            m_PermissionRegistry.RegisterPermission(this, "signguard.bypass", "Bypasses SignGuard text filtering on signs.");
            m_PermissionRegistry.RegisterPermission(this, "signguard.ignorelog", "Skips file logging and Discord webhook alerts for sign edits.");

            m_SignGuardService.Initialize(WorkingDirectory);

            if (m_Configuration.GetValue("debugMode", false))
            {
                m_Logger.LogInformation("SignGuard.OpenMod loaded.");
            }

            return UniTask.CompletedTask;
        }

        protected override UniTask OnUnloadAsync()
        {
            m_SignGuardService.Shutdown();

            if (m_Configuration.GetValue("debugMode", false))
            {
                m_Logger.LogInformation("SignGuard.OpenMod unloaded.");
            }

            return UniTask.CompletedTask;
        }
    }
}
