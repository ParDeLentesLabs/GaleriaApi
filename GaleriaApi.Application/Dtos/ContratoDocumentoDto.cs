namespace GaleriaApi.Application.Dtos;

public record ClausulaDto(string Numero, string Cuerpo);

public record PlantillaContratoDto(
    List<ClausulaDto> Clausulas,
    DateTime? FechaModificacion,
    string? ModificadoPor);

public record GuardarPlantillaDto(List<ClausulaDto> Clausulas);

public record ContratoDescargaDto(int Id, string TipoArchivo, DateTime FechaDescarga, string? Usuario);
