using GaleriaApi.Domain.Entities;

namespace GaleriaApi.Domain.Interfaces.Repositories;

public interface ISerieReciboRepository
{
    Task<IReadOnlyList<SerieRecibo>> ListarPorEmpresaAsync(int empresaId, CancellationToken ct = default);
    Task<SerieRecibo?> ObtenerPorCodigoAsync(int empresaId, string codigo, CancellationToken ct = default);
    Task<int> InsertarAsync(SerieRecibo serie, CancellationToken ct = default);
    Task<int> ActualizarAsync(SerieRecibo serie, CancellationToken ct = default);
    Task<int> EliminarAsync(int serieId, int empresaId, CancellationToken ct = default);
}
