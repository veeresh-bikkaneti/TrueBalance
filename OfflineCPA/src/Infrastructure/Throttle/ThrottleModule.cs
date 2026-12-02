using Application.Uploads;
using Microsoft.Extensions.DependencyInjection;

namespace Infrastructure.Throttle;

public sealed class ThrottleModule : IAdapterModule
{
    public void Register(IServiceCollection services)
    {
        services.AddSingleton<IWrongTryThrottle, WrongTryThrottle>();
    }
}
