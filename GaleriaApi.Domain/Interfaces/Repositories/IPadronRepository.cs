using GaleriaApi.Domain.Entities;

namespace GaleriaApi.Domain.Interfaces.Repositories;

public interface IPadronRepository
{
    Task<IReadOnlyList<Padron>> ListarPorEmpresaAsync(int empresaId, CancellationToken cancellationToken = default);
}
