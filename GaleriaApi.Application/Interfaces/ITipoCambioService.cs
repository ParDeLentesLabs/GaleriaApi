using GaleriaApi.Application.Dtos;
using GaleriaApi.Application.Dtos.Auth;

namespace GaleriaApi.Application.Interfaces;

public interface ITipoCambioService
{
    /// <summary>Obtiene el TC de hoy: desde BD si ya existe, o lo consulta en peruapi.com y lo guarda.</summary>
    Task<ApiResponse<TipoCambioDto>> ObtenerHoyAsync(CancellationToken ct = default);

    /// <summary>Consulta peruapi.com para la fecha indicada y guarda si no existe. Útil para backfill.</summary>
    Task<ApiResponse<TipoCambioDto>> SincronizarFechaAsync(DateOnly fecha, CancellationToken ct = default);

    /// <summary>Lista paginada con filtros opcionales.</summary>
    Task<ApiResponse<TipoCambioPagedDto>> ListarAsync(
        int pagina, int porPagina,
        int? anio, int? mes,
        string? fechaDesde, string? fechaHasta,
        CancellationToken ct = default);
}
