using GaleriaApi.Application.Dtos;

namespace GaleriaApi.Application.Interfaces;

public interface ITiendaService
{
    Task<IReadOnlyList<TiendaDto>> GetAllAsync(CancellationToken cancellationToken = default);
}
