using GaleriaApi.Application.Dtos;

namespace GaleriaApi.Application.Interfaces;

public interface IEnergiaService
{
    Task<EnergiaCalculoDto> ObtenerCalculoAsync(int empresaId, int mes, int anno, CancellationToken ct = default);

    Task<EnergiaConfiguracionDto> GuardarConfiguracionAsync(
        int empresaId, EnergiaConfiguracionDto dto, CancellationToken ct = default);

    Task<EnergiaFilaDto> GuardarLecturaAsync(
        int empresaId, int padronId, int mes, int anno, GuardarLecturaEnergiaDto dto, CancellationToken ct = default);

    Task<int> GuardarLecturasManualesAsync(int empresaId, GuardarLecturasManualesDto dto, CancellationToken ct = default);

    Task<EnergiaConversionDto> ConvertirActualEnAnteriorAsync(int empresaId, CancellationToken ct = default);

    Task<EnergiaConversionDto> ConvertirManualEnActualAsync(
        int empresaId, ConvertirLecturasDto dto, CancellationToken ct = default);

    Task<EnergiaGeneracionDto> GenerarDeudaAsync(int empresaId, GenerarDeudaEnergiaDto dto, CancellationToken ct = default);
}
