using GaleriaApi.Application.Dtos;

namespace GaleriaApi.Application.Interfaces;

/// <summary>El tipo de cambio del día: el que la oficina escribe y con el que cobra en dólares.</summary>
public interface ITipoCambioDiaService
{
    /// <summary>El vigente de esa fecha (o de hoy si no se indica); null si ese día no se cargó.</summary>
    Task<TipoCambioDiaDto?> ObtenerVigenteAsync(int usuarioId, int empresaId, DateTime? fecha, CancellationToken ct = default);

    /// <summary>Histórico, con las correcciones, del más reciente al más antiguo.</summary>
    Task<IReadOnlyList<TipoCambioDiaDto>> ListarAsync(
        int usuarioId, int empresaId, DateTime? desde, DateTime? hasta, bool soloVigentes, int take, CancellationToken ct = default);

    /// <summary>
    /// Guarda el valor del día; si ya había uno, el anterior queda en el histórico. Sin
    /// <paramref name="puedeCorregir"/> solo carga el de hoy y solo si todavía no hay uno.
    /// </summary>
    Task<TipoCambioDiaDto> GuardarAsync(
        int usuarioId, int empresaId, GuardarTipoCambioDiaDto dto, string usuario, bool puedeCorregir,
        CancellationToken ct = default);
}
