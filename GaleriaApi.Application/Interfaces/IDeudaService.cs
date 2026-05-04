using GaleriaApi.Application.Dtos;

namespace GaleriaApi.Application.Interfaces;

public interface IDeudaService
{
    Task<int> GenerarDeudasAlquilerAsync(int usuarioId, int empresaId, GenerarDeudasDto dto, CancellationToken cancellationToken = default);
}
