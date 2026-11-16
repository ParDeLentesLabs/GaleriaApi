using GaleriaApi.Application.Interfaces;

namespace GaleriaApi.Api.BackgroundServices;

/// <summary>
/// Descarga una vez al día el tipo de cambio de SUNAT y lo guarda en la base.
/// Sin esto había que sincronizarlo a mano desde la pantalla de Tipo de Cambio, y los
/// cálculos en dólares (impuestos, cobros, contratos) terminaban usando un valor viejo.
/// Es idempotente: si la fecha ya está registrada no hace nada.
/// </summary>
public sealed class TipoCambioHostedService : BackgroundService
{
    private static readonly TimeSpan EsperaInicial = TimeSpan.FromMinutes(1);
    private static readonly TimeSpan Intervalo     = TimeSpan.FromHours(12);

    /// <summary>Días hacia atrás que se completan en cada corrida (cubre feriados largos).</summary>
    private const int DiasAtras = 7;

    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<TipoCambioHostedService> _logger;

    public TipoCambioHostedService(IServiceScopeFactory scopeFactory, ILogger<TipoCambioHostedService> logger)
    {
        _scopeFactory = scopeFactory;
        _logger       = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!await EsperarAsync(EsperaInicial, stoppingToken)) return;

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                using var scope = _scopeFactory.CreateScope();
                var servicio = scope.ServiceProvider.GetRequiredService<ITipoCambioService>();

                var hoy = DateOnly.FromDateTime(DateTime.Now);
                var registrados = 0;

                for (var i = 0; i < DiasAtras && !stoppingToken.IsCancellationRequested; i++)
                {
                    var fecha = hoy.AddDays(-i);
                    var resultado = await servicio.SincronizarFechaAsync(fecha, stoppingToken);
                    if (resultado.Success) registrados++;
                }

                _logger.LogInformation(
                    "[TipoCambio] Sincronización diaria: {Registrados} de {Total} fechas con dato.",
                    registrados, DiasAtras);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "[TipoCambio] No se pudo sincronizar el tipo de cambio.");
            }

            if (!await EsperarAsync(Intervalo, stoppingToken)) return;
        }
    }

    private static async Task<bool> EsperarAsync(TimeSpan espera, CancellationToken token)
    {
        try
        {
            await Task.Delay(espera, token);
            return true;
        }
        catch (OperationCanceledException)
        {
            return false;
        }
    }
}
