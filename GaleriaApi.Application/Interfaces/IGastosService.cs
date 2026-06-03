namespace GaleriaApi.Application.Interfaces;

public interface IGastosService
{
    Task<IReadOnlyList<string>> ObtenerTiposDocumentoAsync(int empresaId, CancellationToken ct = default);
    Task<GaleriaApi.Application.Dtos.GastoDto?> ObtenerGastoAsync(int empresaId, string documento, string recibo, CancellationToken ct = default);
    Task<string?> ObtenerAfiliadoPorDniAsync(int empresaId, string dni, CancellationToken ct = default);
    Task<GaleriaApi.Application.Dtos.GastoDto> GrabarGastoAsync(int empresaId, GaleriaApi.Application.Dtos.GrabarGastoDto dto, string usuario, CancellationToken ct = default);
    Task EliminarGastoAsync(int empresaId, string documento, string recibo, CancellationToken ct = default);
}
