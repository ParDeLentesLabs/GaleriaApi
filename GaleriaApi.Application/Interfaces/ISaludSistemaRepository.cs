using GaleriaApi.Application.Dtos;

namespace GaleriaApi.Application.Interfaces;

public interface ISaludSistemaRepository
{
    Task<DiskMetricDto> ObtenerDiscoSqlServerAsync(CancellationToken ct = default);

    /// <summary>
    /// Memoria de la instancia, tamaño de cada base (datos/log), tablas más grandes de la base
    /// de la aplicación y versión/inicio del servicio. Nunca lanza: si falta permiso o falla
    /// una consulta devuelve Disponible=false con el mensaje.
    /// </summary>
    Task<SqlServerMetricasDto> ObtenerMetricasSqlServerAsync(CancellationToken ct = default);

    /// <summary>
    /// Guarda una fila de tamaño de la base de la aplicación si aún no hay una para el día UTC actual.
    /// Crea la tabla dbo.SistemaMetricaBaseDatos si no existe (ver migración 018).
    /// </summary>
    Task<bool> RegistrarSnapshotCrecimientoAsync(CancellationToken ct = default);

    /// <summary>Historial de crecimiento de los últimos <paramref name="dias"/> días (vacío si no hay tabla).</summary>
    Task<IReadOnlyList<CrecimientoPuntoDto>> ObtenerCrecimientoAsync(int dias, CancellationToken ct = default);

    /// <summary>Catalogos y datos que la galeria necesita para operar sin tropiezos.</summary>
    Task<IReadOnlyList<RevisionConfiguracionDto>> ObtenerRevisionConfiguracionAsync(
        int empresaId, CancellationToken ct = default);
}
