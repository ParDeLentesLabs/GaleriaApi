using GaleriaApi.Application.Dtos;

namespace GaleriaApi.Application.Interfaces;

public interface IArbitrioService
{
    Task<IReadOnlyList<ArbitrioFactorDto>> ListarFactoresAsync(int empresaId, CancellationToken ct = default);

    Task<ArbitrioFactorDto> CambiarFactorAsync(
        int empresaId, string usuario, CambiarFactorArbitrioDto dto, CancellationToken ct = default);

    Task<ArbitrioCalculoDto> ObtenerCalculoAsync(int empresaId, int mes, int anno, CancellationToken ct = default);

    Task<ArbitrioGeneracionDto> GenerarAsync(
        int empresaId, string usuario, GenerarArbitriosPeriodoDto dto, CancellationToken ct = default);

    Task<IReadOnlyList<ArbitrioGeneracionDto>> ListarGeneracionesAsync(int empresaId, int? anno, CancellationToken ct = default);

    Task<ArbitrioGeneracionConDetalleDto?> ObtenerGeneracionAsync(int empresaId, int generacionId, CancellationToken ct = default);
}
