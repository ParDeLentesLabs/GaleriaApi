using GaleriaApi.Domain.Entities;

namespace GaleriaApi.Domain.Interfaces.Repositories;

public interface ITiendaRepository
{
    Task<IReadOnlyList<Tienda>> GetAllAsync(int empresaId, CancellationToken cancellationToken = default);
}
