using GaleriaApi.Domain.Entities;

namespace GaleriaApi.Domain.Interfaces.Repositories;

public interface IMemorandumRepository
{
    /// <summary>El número que le toca al próximo memorándum del año, sin reservarlo.</summary>
    Task<int> ObtenerSiguienteNumeroAsync(int empresaId, int anio, CancellationToken cancellationToken = default);

    /// <summary>
    /// Registra la emisión con sus cartas. Si el número es correlativo, el correlativo del año sube
    /// hasta él. Falla con <see cref="InvalidOperationException"/> si ese número ya se emitió en el año.
    /// </summary>
    Task<int> EmitirAsync(MemorandumEmision emision, int? numeroCorrelativo, CancellationToken cancellationToken = default);

    /// <summary>Emisiones del año (sin el contenido), la más reciente primero.</summary>
    Task<IReadOnlyList<MemorandumEmision>> ListarEmisionesAsync(int empresaId, int? anio, string? tipo, CancellationToken cancellationToken = default);

    Task<MemorandumEmision?> ObtenerEmisionAsync(int empresaId, int memorandumEmisionId, CancellationToken cancellationToken = default);

    /// <summary>El último memorándum de ese tipo que recibió cada inquilino (clave → memorándum).</summary>
    Task<IReadOnlyDictionary<string, MemorandumPrevio>> ObtenerUltimosPorClaveAsync(
        int empresaId, string tipo, IReadOnlyCollection<string> claves, CancellationToken cancellationToken = default);
}
