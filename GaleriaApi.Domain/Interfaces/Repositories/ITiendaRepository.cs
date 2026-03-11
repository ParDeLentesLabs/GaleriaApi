using GaleriaApi.Domain.Entities;

namespace GaleriaApi.Domain.Interfaces.Repositories;

public interface ITiendaRepository
{
    Task<IReadOnlyList<Tienda>> GetAllAsync(CancellationToken cancellationToken = default);
}
