using GaleriaApi.Application.Dtos;

namespace GaleriaApi.Application.Interfaces;

public interface IContratoDocumentoService
{
    Task<byte[]> GenerarWordAsync(int usuarioId, int empresaId, int padronId, string? usuario, CancellationToken ct = default);
    Task<byte[]> GenerarPdfAsync(int usuarioId, int empresaId, int padronId, string? usuario, CancellationToken ct = default);
    Task<byte[]> GenerarAdendaWordAsync(int usuarioId, int empresaId, int padronId, int ampliacionId, string? usuario, CancellationToken ct = default);
    Task<byte[]> GenerarAdendaPdfAsync(int usuarioId, int empresaId, int padronId, int ampliacionId, string? usuario, CancellationToken ct = default);
    Task<PlantillaContratoDto> ObtenerPlantillaAsync(int empresaId, CancellationToken ct = default);
    Task GuardarPlantillaAsync(int empresaId, GuardarPlantillaDto dto, string? usuario, CancellationToken ct = default);
    Task<List<ContratoDescargaDto>> ListarDescargasAsync(int usuarioId, int empresaId, int padronId, CancellationToken ct = default);
}
