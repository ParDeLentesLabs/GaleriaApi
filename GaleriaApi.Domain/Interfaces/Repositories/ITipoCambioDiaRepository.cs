using GaleriaApi.Domain.Entities;

namespace GaleriaApi.Domain.Interfaces.Repositories;

/// <summary>El tipo de cambio que escribe la oficina y su histórico.</summary>
public interface ITipoCambioDiaRepository
{
    /// <summary>El vigente de esa fecha, o null si ese día todavía no se cargó.</summary>
    Task<TipoCambioDia?> ObtenerVigenteAsync(int empresaId, DateTime fecha, CancellationToken ct = default);

    /// <summary>Una fila concreta del histórico (la que quedó guardada en un cobro).</summary>
    Task<TipoCambioDia?> ObtenerPorIdAsync(int empresaId, int tipoCambioDiaId, CancellationToken ct = default);

    /// <summary>El histórico completo, del más reciente al más antiguo, con las correcciones.</summary>
    Task<IReadOnlyList<TipoCambioDia>> ListarAsync(
        int empresaId, DateTime? desde, DateTime? hasta, bool soloVigentes, int take, CancellationToken ct = default);

    /// <summary>
    /// Guarda un valor para esa fecha. Si ya había uno, deja de ser el vigente y queda en el
    /// histórico; el nuevo pasa a ser el que usan los cobros de ese día.
    /// Con <paramref name="soloSiNoHay"/> no corrige: si ese día ya tiene valor no guarda nada y
    /// devuelve null (es la carga de quien cobra, que no puede corregir).
    /// </summary>
    Task<TipoCambioDia?> RegistrarAsync(
        int empresaId, DateTime fecha, decimal valor, string? usuario, string? observacion,
        bool soloSiNoHay = false, CancellationToken ct = default);
}
