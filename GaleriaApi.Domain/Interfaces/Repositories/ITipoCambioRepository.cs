using GaleriaApi.Domain.Entities;

namespace GaleriaApi.Domain.Interfaces.Repositories;

public interface ITipoCambioRepository
{
    Task<TipoCambioSunat?> ObtenerPorFechaAsync(DateOnly fecha, CancellationToken ct = default);
    Task<bool> ExistePorFechaAsync(DateOnly fecha, CancellationToken ct = default);
    Task<int> InsertarAsync(TipoCambioSunat entity, CancellationToken ct = default);
    Task<(IReadOnlyList<TipoCambioSunat> Items, int Total)> ListarPagedAsync(
        int pagina, int porPagina,
        int? anio, int? mes,
        DateOnly? fechaDesde, DateOnly? fechaHasta,
        CancellationToken ct = default);
}
