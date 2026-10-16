using GaleriaApi.Infrastructure.Data;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace GaleriaApi.Infrastructure.Repositories;

/// <summary>
/// Deja el esquema al día al arrancar la API: las tablas de la migración 027 (renovaciones y
/// memorándums), el ensanche de columnas de la 028 y las columnas del impuesto de arrendamiento
/// de la 031, y el registro de anulaciones de recibos de la 039. Antes esto solo ocurría cuando alguien
/// entraba al memorándum o al historial, así que en una base recién publicada las columnas
/// podían quedarse cortas hasta que alguien abriera esas pantallas.
/// Es idempotente y no interrumpe el arranque si falla: solo lo deja anotado en el log.
/// </summary>
public sealed class EsquemaSeeder : BaseRepository
{
    private readonly ILogger<EsquemaSeeder> _logger;

    public EsquemaSeeder(IConfiguration configuration, ILogger<EsquemaSeeder> logger) : base(configuration)
    {
        _logger = logger;
    }

    public async Task AsegurarAsync(CancellationToken ct = default)
    {
        try
        {
            await using var conn = CreateConnection();
            await conn.OpenAsync(ct);
            await EsquemaFase2.AsegurarAsync(conn, ct);
            _logger.LogInformation("Esquema al día (migraciones 027, 028, 031 a 037 y 039).");
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "No se pudo asegurar el esquema al arrancar; se reintentará al usar las pantallas.");
        }
    }
}
