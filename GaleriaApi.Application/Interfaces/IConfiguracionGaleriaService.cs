using GaleriaApi.Application.Dtos;

namespace GaleriaApi.Application.Interfaces;

public interface IConfiguracionGaleriaService
{
    Task<ConfiguracionGaleriaDto> ObtenerODefaultAsync(int usuarioId, int empresaId, CancellationToken ct = default);
    Task<ConfiguracionGaleriaDto> GuardarAsync(int usuarioId, int empresaId, ConfiguracionGaleriaSaveDto dto, CancellationToken ct = default);
}
