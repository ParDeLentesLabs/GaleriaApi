using GaleriaApi.Domain.Entities;

namespace GaleriaApi.Domain.Interfaces.Repositories;

public interface ITipoCambioRepository
{
    Task<TipoCambioSunat?> ObtenerPorFechaAsync(DateOnly fecha, CancellationToken ct = default);
    Task<bool> ExistePorFechaAsync(DateOnly fecha, CancellationToken ct = default);

    /// <summary>Ultimo tipo de cambio registrado en o antes de la fecha indicada.</summary>
    Task<TipoCambioSunat?> ObtenerUltimoHastaAsync(DateOnly fecha, CancellationToken ct = default);
    Task<int> InsertarAsync(TipoCambioSunat entity, CancellationToken ct = default);

    /// <summary>Graba el tipo de cambio de una fecha aunque ya exista (lo escribe el usuario).</summary>
    Task<int> GuardarAsync(TipoCambioSunat entity, CancellationToken ct = default);

    /// <summary>Borra el tipo de cambio de una fecha. Devuelve false si no había ninguno.</summary>
    Task<bool> EliminarAsync(DateOnly fecha, CancellationToken ct = default);
    Task<(IReadOnlyList<TipoCambioSunat> Items, int Total)> ListarPagedAsync(
        int pagina, int porPagina,
        int? anio, int? mes,
        DateOnly? fechaDesde, DateOnly? fechaHasta,
        CancellationToken ct = default);
}
