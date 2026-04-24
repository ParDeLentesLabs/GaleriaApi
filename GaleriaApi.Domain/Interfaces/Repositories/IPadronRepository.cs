using GaleriaApi.Domain.Entities;

namespace GaleriaApi.Domain.Interfaces.Repositories;

public interface IPadronRepository
{
    Task<IReadOnlyList<Padron>> ListarPorEmpresaAsync(int empresaId, CancellationToken cancellationToken = default);
    Task<int> CrearAsync(int empresaId, PadronSaveModel model, CancellationToken cancellationToken = default);
    Task<bool> ActualizarAsync(int empresaId, int padronId, PadronSaveModel model, CancellationToken cancellationToken = default);
    Task<bool> EliminarAsync(int empresaId, int padronId, CancellationToken cancellationToken = default);
    Task<int?> RenovarAsync(int empresaId, int padronId, CancellationToken cancellationToken = default);
}
