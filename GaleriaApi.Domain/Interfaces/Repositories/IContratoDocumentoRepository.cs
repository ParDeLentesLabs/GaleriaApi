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
}
