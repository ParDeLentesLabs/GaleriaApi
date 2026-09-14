namespace GaleriaApi.Domain.Interfaces.Repositories;

using GaleriaApi.Domain.Entities;

public interface IArbitrioRepository
{
    /// <summary>El último factor registrado para la empresa, o null si nunca se configuró.</summary>
    Task<ArbitrioFactor?> ObtenerFactorVigenteAsync(int empresaId, CancellationToken ct = default);

    /// <summary>Histórico de factores, del más reciente al más antiguo.</summary>
    Task<IReadOnlyList<ArbitrioFactor>> ListarFactoresAsync(int empresaId, int maximo, CancellationToken ct = default);

    /// <summary>Registra un factor nuevo. Nunca modifica ni borra los anteriores.</summary>
    Task<ArbitrioFactor> RegistrarFactorAsync(
        int empresaId, decimal valor, string usuario, string? observacion, CancellationToken ct = default);

    /// <summary>
    /// Todas las tiendas activas del catálogo, con su contrato si lo tienen y cómo quedaron en el
    /// último guardado del período.
    /// </summary>
    Task<IReadOnlyList<ArbitrioTienda>> ObtenerTiendasAsync(int empresaId, int mes, int anno, CancellationToken ct = default);

    /// <summary>El guardado vigente del período (el último), o null si todavía no se guardó.</summary>
    Task<ArbitrioGeneracion?> ObtenerUltimoGuardadoAsync(int empresaId, int mes, int anno, CancellationToken ct = default);

    /// <summary>Si el último guardado de la galería, de cualquier período, fue en soles enteros; null si no hay ninguno.</summary>
    Task<bool?> ObtenerUltimoRedondeoAsync(int empresaId, CancellationToken ct = default);

    /// <summary>
    /// Guarda los arbitrios del período con la foto de todas las tiendas; reemplaza al guardado
    /// anterior, que queda en el historial. No crea cargos ni cuotas: el arbitrio lo paga la
    /// administración. Lanza InvalidOperationException si no hay factor, si no hay nada que
    /// guardar o nada cambió, o si otro guardado del mismo período está en curso.
    /// </summary>
    Task<ArbitrioGeneracionResultado> GenerarAsync(int empresaId, GenerarArbitriosRequest request, CancellationToken ct = default);

    Task<IReadOnlyList<ArbitrioGeneracion>> ListarGeneracionesAsync(int empresaId, int? anno, int maximo, CancellationToken ct = default);

    Task<ArbitrioGeneracionResultado?> ObtenerGeneracionAsync(int empresaId, int generacionId, CancellationToken ct = default);
}
