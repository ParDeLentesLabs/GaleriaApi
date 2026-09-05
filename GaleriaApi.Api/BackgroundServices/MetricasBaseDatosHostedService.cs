using GaleriaApi.Application.Interfaces;

namespace GaleriaApi.Api.BackgroundServices;

/// <summary>
/// Registra una vez al día el tamaño de la base de datos (dbo.SistemaMetricaBaseDatos) para que
/// el panel "Estado del Sistema" pueda graficar el crecimiento aunque nadie abra la pantalla.
/// La misma operación se dispara al consultar el panel; ambas son idempotentes por día UTC.
/// </summary>
public sealed class MetricasBaseDatosHostedService : BackgroundService
{
    private static readonly TimeSpan EsperaInicial = TimeSpan.FromMinutes(2);
    private static readonly TimeSpan Intervalo     = TimeSpan.FromHours(24);

    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<MetricasBaseDatosHostedService> _logger;

    public MetricasBaseDatosHostedService(IServiceScopeFactory scopeFactory, ILogger<MetricasBaseDatosHostedService> logger)
    {
        _scopeFactory = scopeFactory;
        _logger       = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        // Dejar que la API termine de arrancar antes de tocar la base
        if (!await EsperarAsync(EsperaInicial, stoppingToken)) return;

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                using var scope = _scopeFactory.CreateScope();
                var repo = scope.ServiceProvider.GetRequiredService<ISaludSistemaRepository>();
                var insertado = await repo.RegistrarSnapshotCrecimientoAsync(stoppingToken);
                _logger.LogInformation("[MetricasBaseDatos] Snapshot diario {Resultado}.", insertado ? "registrado" : "ya existía para hoy");
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "[MetricasBaseDatos] No se pudo registrar el snapshot diario.");
            }

            if (!await EsperarAsync(Intervalo, stoppingToken)) return;
        }
    }

    private static async Task<bool> EsperarAsync(TimeSpan lapso, CancellationToken ct)
    {
        try { await Task.Delay(lapso, ct); return true; }
        catch (OperationCanceledException) { return false; }
    }
}
