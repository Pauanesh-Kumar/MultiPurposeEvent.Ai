using Microsoft.Extensions.DependencyInjection;
using MultiPurposeEvent.Application.Common;

namespace MultiPurposeEvent.Application;

public static class DependencyInjection
{
    public static IServiceCollection AddApplication(this IServiceCollection services)
    {
        services.AddMediatR(c => c.RegisterServicesFromAssemblyContaining<RagService>());
        services.AddScoped<RagService>();
        return services;
    }
}
