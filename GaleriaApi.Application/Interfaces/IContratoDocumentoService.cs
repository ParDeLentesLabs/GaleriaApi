using GaleriaApi.Domain.Entities;
using GaleriaApi.Application.Dtos;

namespace GaleriaApi.Application.Interfaces;

public interface IContratoDocumentoService
{
    Task<byte[]> GenerarWordAsync(int usuarioId, int empresaId, int padronId, string? usuario, CancellationToken ct = default);
    Task<byte[]> GenerarPdfAsync(int usuarioId, int empresaId, int padronId, string? usuario, CancellationToken ct = default);
    Task<byte[]> GenerarAdendaWordAsync(int usuarioId, int empresaId, int padronId, int ampliacionId, string? usuario, CancellationToken ct = default);
    Task<byte[]> GenerarAdendaPdfAsync(int usuarioId, int empresaId, int padronId, int ampliacionId, string? usuario, CancellationToken ct = default);
    Task<PlantillaContratoDto> ObtenerPlantillaAsync(int empresaId, CancellationToken ct = default);
    Task<GuardarPlantillaResultadoDto> GuardarPlantillaAsync(int empresaId, GuardarPlantillaDto dto, AutoriaCambio autoria, CancellationToken ct = default);
    /// <summary>El contrato en PDF con las cláusulas sin guardar y datos de ejemplo.</summary>
    Task<byte[]> VistaPreviaPlantillaAsync(int empresaId, GuardarPlantillaDto dto, CancellationToken ct = default);
    Task<List<PlantillaVersionDto>> ListarVersionesAsync(int empresaId, CancellationToken ct = default);
    Task<PlantillaVersionDetalleDto?> ObtenerVersionAsync(int empresaId, int version, CancellationToken ct = default);
    /// <summary>Le fija al contrato la versión vigente de la plantilla (si todavía no tiene una). Se llama al registrarlo.</summary>
    Task FijarPlantillaAsync(int empresaId, int padronId, string origen, CancellationToken ct = default);
    Task<List<ContratoDescargaDto>> ListarDescargasAsync(int usuarioId, int empresaId, int padronId, CancellationToken ct = default);

    // Contrato firmado (escaneado)
    Task<ContratoDocumentosDto> ObtenerDocumentosAsync(int usuarioId, int empresaId, int padronId, CancellationToken ct = default);
    Task<ContratoArchivoDto> SubirFirmadoAsync(int usuarioId, int empresaId, int padronId, Stream contenido, string nombreOriginal, long tamanioBytes,
        int? ampliacionId, string? observacion, string? usuario, CancellationToken ct = default);
    Task<(ContratoArchivoDto Archivo, Stream Contenido)?> AbrirFirmadoAsync(int usuarioId, int empresaId, int padronId, int archivoId, CancellationToken ct = default);
    Task<bool> QuitarFirmadoAsync(int usuarioId, int empresaId, int padronId, int archivoId, string? motivo, string? usuario, CancellationToken ct = default);
    Task<IReadOnlyDictionary<int, int>> ContarFirmadosAsync(int empresaId, IReadOnlyCollection<int> padronIds, CancellationToken ct = default);
}
