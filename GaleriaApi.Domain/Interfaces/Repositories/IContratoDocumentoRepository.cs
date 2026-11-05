using GaleriaApi.Domain.Entities;

namespace GaleriaApi.Domain.Interfaces.Repositories;

public record ContratoData(
    int PadronId,
    string Puesto,
    string Nombre,
    string? Dni,
    string? Ruc,
    string? Direccion,
    decimal? Metraje,
    decimal? PagoMensual,
    decimal? NumeroMeses,
    DateTime? FechaInicio,
    DateTime? FechaFin,
    string? Moneda,
    string? Upe,
    string? PisoNombre,
    string ArrendadorNombre,
    string? ArrendadorRuc,
    string? ArrendadorDireccion
);

public interface IContratoDocumentoRepository
{
    Task<ContratoData?> ObtenerDatosContratoAsync(int empresaId, int padronId, CancellationToken ct = default);
    Task<PlantillaContrato?> ObtenerPlantillaAsync(int empresaId, CancellationToken ct = default);
    Task GuardarPlantillaAsync(int empresaId, List<ClausulaContrato> clausulas, string? usuario, CancellationToken ct = default);
    Task RegistrarDescargaAsync(int empresaId, int padronId, string tipoArchivo, string? usuario, CancellationToken ct = default);
    Task<List<ContratoDescarga>> ListarDescargasAsync(int empresaId, int padronId, CancellationToken ct = default);

    // ── versiones de la plantilla ────────────────────────────────────────────
    /// <summary>La última versión guardada de la plantilla de la galería; null si nunca se guardó ninguna.</summary>
    Task<PlantillaContratoVersion?> ObtenerVersionVigenteAsync(int empresaId, CancellationToken ct = default);
    Task<PlantillaContratoVersion?> ObtenerVersionAsync(int empresaId, int version, CancellationToken ct = default);
    /// <summary>Todas las versiones, la más nueva primero, sin las cláusulas y con cuántos contratos usa cada una.</summary>
    Task<IReadOnlyList<PlantillaContratoVersion>> ListarVersionesAsync(int empresaId, CancellationToken ct = default);
    /// <summary>
    /// Guarda las cláusulas como versión nueva (la siguiente a la última) y deja dbo.PlantillaContrato igual. Si son
    /// idénticas a la última versión no crea ninguna y devuelve esa. <paramref name="soloSiNoHay"/>: solo la crea si la
    /// galería no tiene ninguna (la plantilla de fábrica pasa a ser la versión 1) y no toca dbo.PlantillaContrato.
    /// </summary>
    Task<PlantillaContratoVersion> GuardarVersionAsync(int empresaId, List<ClausulaContrato> clausulas, AutoriaCambio autoria, bool soloSiNoHay, CancellationToken ct = default);
    /// <summary>La versión fijada al contrato; null si todavía no tiene.</summary>
    Task<PlantillaDeContrato?> ObtenerPlantillaDeContratoAsync(int empresaId, int padronId, CancellationToken ct = default);
    /// <summary>Le fija al contrato la última versión de la plantilla si todavía no tiene una. No cambia la que ya tenga.</summary>
    Task FijarPlantillaAsync(int empresaId, int padronId, string origen, CancellationToken ct = default);

    // ── contrato firmado (escaneado) ─────────────────────────────────────────
    Task<IReadOnlyList<ContratoArchivo>> ListarArchivosAsync(int empresaId, int padronId, bool incluirQuitados, CancellationToken ct = default);
    Task<ContratoArchivo?> ObtenerArchivoAsync(int empresaId, int padronId, int archivoId, CancellationToken ct = default);
    Task<int> CrearArchivoAsync(ContratoArchivo archivo, CancellationToken ct = default);
    Task<bool> QuitarArchivoAsync(int empresaId, int padronId, int archivoId, string? usuario, string motivo, CancellationToken ct = default);
    /// <summary>Cuántos archivos firmados (sin quitar) tiene cada contrato de la lista.</summary>
    Task<IReadOnlyDictionary<int, int>> ContarArchivosAsync(int empresaId, IReadOnlyCollection<int> padronIds, CancellationToken ct = default);
}
