using GaleriaApi.Application.Interfaces;
using GaleriaApi.Domain.Services;

namespace GaleriaApi.Api.BackgroundServices;

/// <summary>
/// Cierre automático de caja: a las 00:00 de Lima cierra la caja del día que terminó si nadie la cerró (decisión del
/// usuario del 07/12/2026). Corre también al arrancar y cada hora, y se pone al día con los días que hayan quedado sin
/// registro de cierre (la API apagada a medianoche); un día pasado cuenta como cerrado igual. Idempotente.
/// </summary>
public sealed class CierreCajaHostedService : BackgroundService
{
    private static readonly TimeSpan EsperaInicial = TimeSpan.FromSeconds(45);

    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<CierreCajaHostedService> _logger;

    public CierreCajaHostedService(IServiceScopeFactory scopeFactory, ILogger<CierreCajaHostedService> logger)
    {
        _scopeFactory = scopeFactory;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!await EsperarAsync(EsperaInicial, stoppingToken)) return;

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                using var scope = _scopeFactory.CreateScope();
                var caja = scope.ServiceProvider.GetRequiredService<ICajaCierreService>();
                var cerrados = await caja.CerrarDiasPasadosAsync(stoppingToken);
                if (cerrados > 0)
                    _logger.LogInformation("[CierreCaja] {Cerrados} día(s) de caja cerrados automáticamente.", cerrados);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "[CierreCaja] No se pudo hacer el cierre automático de caja.");
            }

            // La misma cadencia que la activación de contratos a futuro: cada hora y justo después de la medianoche de Lima.
            if (!await EsperarAsync(ContratosFuturosHostedService.HastaLaProximaVuelta(HoraPeru.Ahora()), stoppingToken)) return;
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
