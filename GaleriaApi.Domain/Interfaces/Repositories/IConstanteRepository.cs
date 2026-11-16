using GaleriaApi.Domain.Entities;

namespace GaleriaApi.Domain.Interfaces.Repositories;

public interface IConstanteRepository
{
    Task<IReadOnlyList<Constante>> ListarPorEmpresaAsync(int empresaId, CancellationToken ct = default);
    Task<Constante?> ObtenerPorClaveAsync(int empresaId, string clave, CancellationToken ct = default);
    Task<int> ActualizarAsync(int empresaId, string clave, string valor, CancellationToken ct = default);
    Task<int> InsertarAsync(Constante constante, CancellationToken ct = default);
    Task<int> EliminarAsync(int constanteId, int empresaId, CancellationToken ct = default);
}
