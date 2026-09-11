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

    /// <summary>Todas las tiendas activas del catálogo, con su contrato si lo tienen y el estado del período.</summary>
    Task<IReadOnlyList<ArbitrioTienda>> ObtenerTiendasAsync(int empresaId, int mes, int anno, CancellationToken ct = default);

    /// <summary>
    /// Genera las deudas del período en una sola transacción y guarda la foto de todas las
    /// tiendas. Lanza InvalidOperationException si no hay factor, si no hay nada nuevo que
    /// generar o si otra generación del mismo período está en curso.
    /// </summary>
    Task<ArbitrioGeneracionResultado> GenerarAsync(int empresaId, GenerarArbitriosRequest request, CancellationToken ct = default);

    Task<IReadOnlyList<ArbitrioGeneracion>> ListarGeneracionesAsync(int empresaId, int? anno, int maximo, CancellationToken ct = default);

    Task<ArbitrioGeneracionResultado?> ObtenerGeneracionAsync(int empresaId, int generacionId, CancellationToken ct = default);
}
