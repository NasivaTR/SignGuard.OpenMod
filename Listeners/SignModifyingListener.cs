using System.Threading.Tasks;
using OpenMod.API.Eventing;
using OpenMod.Unturned.Building.Events;
using SignGuard.OpenMod.Services;

namespace SignGuard.OpenMod.Listeners
{
    public class SignModifyingListener : IEventListener<UnturnedSignModifyingEvent>
    {
        private readonly ISignGuardService m_SignGuardService;

        public SignModifyingListener(ISignGuardService signGuardService)
        {
            m_SignGuardService = signGuardService;
        }

        public Task HandleEventAsync(object? sender, UnturnedSignModifyingEvent @event)
        {
            return m_SignGuardService.HandleSignModifyingAsync(@event);
        }
    }
}
