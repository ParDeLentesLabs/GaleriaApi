using GaleriaApi.Domain.Interfaces.Repositories;
using GaleriaApi.Domain.Services;

namespace GaleriaApi.Api.BackgroundServices;

/// <summary>
/// Pone en marcha los contratos firmados por adelantado: el día en que empieza un contrato FUTURO (fecha de Lima)
/// pasa a ACTUAL y el que reemplaza en la misma tienda queda VENCIDO. Corre al arrancar, cada hora y justo después
/// de la medianoche de Lima, en todas las galerías. Es idempotente: si no hay nada que activar no cambia nada.
/// </summary>
public sealed class ContratosFuturosHostedService : BackgroundService
{
    private static readonly TimeSpan EsperaInicial = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan Intervalo     = TimeSpan.FromHours(1);

    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<ContratosFuturosHostedService> _logger;

    public ContratosFuturosHostedService(IServiceScopeFactory scopeFactory, ILogger<ContratosFuturosHostedService> logger)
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
                var padron = scope.ServiceProvider.GetRequiredService<IPadronRepository>();
                var activados = await padron.ActivarContratosFuturosAsync(stoppingToken);
                if (activados > 0)
                {
                    _logger.LogInformation("[ContratosFuturos] {Activados} contrato(s) a futuro pasaron a ACTUAL.", activados);
                }
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "[ContratosFuturos] No se pudieron activar los contratos a futuro.");
            }

            if (!await EsperarAsync(HastaLaProximaVuelta(HoraPeru.Ahora()), stoppingToken)) return;
        }
    }

    /// <summary>Una hora, o menos si antes llega la medianoche de Lima (el contrato entra el mismo día que empieza).</summary>
    public static TimeSpan HastaLaProximaVuelta(DateTime ahoraLima)
    {
        var medianoche = ahoraLima.Date.AddDays(1).AddMinutes(1) - ahoraLima;
        return medianoche < Intervalo ? medianoche : Intervalo;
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
