using GaleriaApi.Domain.Entities;

namespace GaleriaApi.Domain.Interfaces.Repositories;

public interface IDeudaRepository
{
    Task<int> GenerarLoteAsync(int empresaId, IReadOnlyList<DeudaLinea> lineas, CancellationToken cancellationToken = default);
}
