using GaleriaApi.Application.Interfaces.Auth;
using GaleriaApi.Application.Interfaces;
using GaleriaApi.Application.Services.Auth;
using GaleriaApi.Application.Services;
using Microsoft.Extensions.DependencyInjection;

namespace GaleriaApi.Application;

public static class DependencyInjection
{
    public static IServiceCollection AddApplication(this IServiceCollection services)
    {
        services.AddScoped<ITiendaService, TiendaService>();
        services.AddScoped<ILocalComercialService, LocalComercialService>();
        services.AddScoped<IDeudaService, DeudaService>();
        services.AddScoped<IAuthService, AuthService>();
        services.AddScoped<IAccesosService, AccesosService>();
        services.AddScoped<IGaleriasService, GaleriasService>();
        // Las sesiones de trabajo: el servicio es por pedido y la caché es una sola para todo el servidor.
        services.AddScoped<ISesionService, SesionService>();
        services.AddSingleton<SesionCache>();
        services.AddScoped<IPisoService, PisoService>();
        services.AddScoped<ISituacionActualService, SituacionActualService>();
        services.AddScoped<ICobranzaService, CobranzaService>();
        services.AddScoped<ICajaCierreService, CajaCierreService>();
        services.AddScoped<IPadronService, PadronService>();
        services.AddScoped<IHistorialService, HistorialService>();
        services.AddScoped<IMemorandumService, MemorandumService>();
        services.AddScoped<IRecibosMantenimientoService, RecibosMantenimientoService>();
        services.AddScoped<IInquilinoService, InquilinoService>();
        services.AddScoped<IGastoMantenimientoService, GastoMantenimientoService>();
        services.AddScoped<IArbitrioService, ArbitrioService>();
        services.AddScoped<IEnergiaService, EnergiaService>();
        services.AddScoped<IGastosService, GastosService>();
        services.AddScoped<IEgresoCajaService, EgresoCajaService>();
        services.AddScoped<ITipoCambioService, TipoCambioService>();
        services.AddScoped<ITipoCambioDiaService, TipoCambioDiaService>();
        services.AddScoped<IConstanteService, ConstanteService>();
        services.AddScoped<ISerieReciboService, SerieReciboService>();
        services.AddScoped<IReportesService, ReportesService>();
        services.AddScoped<IImpuestosService, ImpuestosService>();
        services.AddScoped<IInicioService, InicioService>();
        services.AddScoped<IConceptoEgresoService, ConceptoEgresoService>();
        services.AddScoped<IDescuentoService, DescuentoService>();
        services.AddScoped<IConfiguracionGaleriaService, ConfiguracionGaleriaService>();
        services.AddScoped<ISaludSistemaService, SaludSistemaService>();
        services.AddScoped<IContratoDocumentoService, ContratoDocumentoService>();
        return services;
    }
}
