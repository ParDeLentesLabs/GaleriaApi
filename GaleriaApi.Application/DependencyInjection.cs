using GaleriaApi.Application.Interfaces;
using GaleriaApi.Application.Services;
using Microsoft.Extensions.DependencyInjection;

namespace GaleriaApi.Application;

public static class DependencyInjection
{
    public static IServiceCollection AddApplication(this IServiceCollection services)
    {
        services.AddScoped<ITiendaService, TiendaService>();
        return services;
    }
}
