using GaleriaApi.Application.Dtos;

namespace GaleriaApi.Application.Interfaces;

public interface ISaludSistemaService
{
    Task<SaludSistemaDto> ObtenerAsync(int empresaId, CancellationToken ct = default);
}
