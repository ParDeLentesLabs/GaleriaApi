using GaleriaApi.Application.Interfaces.Security;
using GaleriaApi.Application.Interfaces;
using GaleriaApi.Domain.Interfaces.Repositories.Auth;
using GaleriaApi.Domain.Interfaces.Repositories;
using GaleriaApi.Infrastructure.External;
using GaleriaApi.Infrastructure.Repositories.Auth;
using GaleriaApi.Infrastructure.Repositories;
using GaleriaApi.Infrastructure.Security;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace GaleriaApi.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {
        _ = configuration.GetConnectionString("DefaultConnection")
            ?? throw new InvalidOperationException("La cadena de conexion 'DefaultConnection' no esta configurada.");
        _ = configuration["JwtSettings:SecretKey"]
            ?? throw new InvalidOperationException("JwtSettings:SecretKey no esta configurado.");

        services.AddScoped<ITiendaRepository, TiendaRepository>();
        services.AddScoped<ILocalComercialRepository, LocalComercialRepository>();
        services.AddScoped<IDeudaRepository, DeudaRepository>();
        services.AddScoped<IPisoRepository, PisoRepository>();
        services.AddScoped<ISituacionActualRepository, SituacionActualRepository>();
        services.AddScoped<ICobranzaRepository, CobranzaRepository>();
        services.AddScoped<ICajaCierreRepository, CajaCierreRepository>();
        services.AddScoped<IPadronRepository, PadronRepository>();
        services.AddScoped<IHistorialRepository, HistorialRepository>();
        services.AddScoped<IMemorandumRepository, MemorandumRepository>();
        services.AddScoped<IRecibosMantenimientoRepository, RecibosMantenimientoRepository>();
        services.AddScoped<IUsuarioRepository, UsuarioRepository>();
        services.AddScoped<IRolRepository, RolRepository>();
        services.AddScoped<IModuloRepository, ModuloRepository>();
        services.AddScoped<IEmpresaRepository, EmpresaRepository>();
        services.AddScoped<IGaleriaDatosRepository, EmpresaRepository>();
        services.AddScoped<IAuditoriaSeguridadRepository, AuditoriaSeguridadRepository>();
        services.AddScoped<IBloqueoIngresoRepository, BloqueoIngresoRepository>();
        services.AddScoped<ISesionUsuarioRepository, SesionUsuarioRepository>();
        services.AddScoped<IAvisoSeguridadRepository, AvisoSeguridadRepository>();
        services.AddScoped<IControlAccesosRepository, ControlAccesosRepository>();
        services.AddScoped<IInquilinoRepository, InquilinoRepository>();
        services.AddScoped<IGastoMantenimientoRepository, GastoMantenimientoRepository>();
        services.AddScoped<IArbitrioRepository, ArbitrioRepository>();
        services.AddScoped<IEnergiaRepository, EnergiaRepository>();
        services.AddScoped<IGastosRepository, GastosRepository>();
        services.AddScoped<ITipoCambioRepository, TipoCambioRepository>();
        services.AddScoped<ITipoCambioDiaRepository, TipoCambioDiaRepository>();
        services.AddScoped<IExternalTipoCambioClient, PeruApiTipoCambioClient>();
        services.AddScoped<IConstanteRepository, ConstanteRepository>();
        services.AddScoped<ISerieReciboRepository, SerieReciboRepository>();
        services.AddScoped<IReportesRepository, ReportesRepository>();
        services.AddScoped<IImpuestosRepository, ImpuestosRepository>();
        services.AddScoped<IInicioRepository, InicioRepository>();
        services.AddScoped<IConceptoEgresoRepository, ConceptoEgresoRepository>();
        services.AddScoped<IDescuentoRepository, DescuentoRepository>();
        services.AddScoped<ITiendaDocumentoRepository, TiendaDocumentoRepository>();
        services.AddScoped<IConfiguracionGaleriaRepository, ConfiguracionGaleriaRepository>();
        services.AddScoped<GaleriaApi.Application.Interfaces.ISaludSistemaRepository, SaludSistemaRepository>();
        services.AddScoped<IContratoDocumentoRepository, ContratoDocumentoRepository>();

        // HttpClient para consumir peruapi.com (tipo de cambio SUNAT)
        services.AddHttpClient("PeruApi", client =>
        {
            client.Timeout = TimeSpan.FromSeconds(10);
            client.DefaultRequestHeaders.Add("Accept", "application/json");
        });

        services.AddSingleton<IPasswordHasher, PasswordHasher>();
        services.AddSingleton<IJwtTokenGenerator>(sp => new JwtTokenGenerator(
            secretKey: configuration["JwtSettings:SecretKey"]!,
            issuer: configuration["JwtSettings:Issuer"] ?? "GaleriaApi",
            audience: configuration["JwtSettings:Audience"] ?? "GaleriaApi.Client",
            expirationMinutes: int.Parse(configuration["JwtSettings:ExpirationMinutes"] ?? "60"),
            preAuthExpirationMinutes: int.Parse(configuration["JwtSettings:PreAuthExpirationMinutes"] ?? "5")));

        return services;
    }
}
