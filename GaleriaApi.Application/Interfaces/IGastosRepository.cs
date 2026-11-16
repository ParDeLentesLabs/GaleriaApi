using GaleriaApi.Application.Dtos;

namespace GaleriaApi.Application.Interfaces;

public interface IGastosRepository
{
    Task<IReadOnlyList<string>> ObtenerTiposDocumentoAsync(int empresaId, CancellationToken ct = default);
    Task<GastoDto?> ObtenerGastoAsync(int empresaId, string documento, string recibo, CancellationToken ct = default);
    Task<string?> ObtenerAfiliadoPorDniAsync(int empresaId, string dni, CancellationToken ct = default);
    Task<GastoDto> GrabarGastoAsync(int empresaId, GrabarGastoDto dto, string usuario, CancellationToken ct = default);
    Task<int> EliminarGastoAsync(int empresaId, string documento, string recibo, CancellationToken ct = default);
}
