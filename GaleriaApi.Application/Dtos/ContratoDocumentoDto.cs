namespace GaleriaApi.Application.Dtos;

public record ClausulaDto(string Numero, string Cuerpo);

/// <summary>La plantilla que se edita: la última versión (<see cref="Version"/> null si la galería todavía no tiene ninguna).</summary>
public record PlantillaContratoDto(
    List<ClausulaDto> Clausulas,
    DateTime? FechaModificacion,
    string? ModificadoPor,
    int? Version);

public record GuardarPlantillaDto(List<ClausulaDto> Clausulas);

/// <summary><see cref="Nueva"/>: false si las cláusulas eran las mismas de la última versión (no se crea otra).</summary>
public record GuardarPlantillaResultadoDto(int Version, bool Nueva);

/// <summary>Quién guardó una versión y desde dónde (null en las de antes de registrarlo y en la que arma el sistema).</summary>
public record AutoriaDto(string? Rol, string? Ip, string? Navegador, string? EquipoNombre, string? EquipoId);

public record PlantillaVersionDto(int Version, DateTime FechaRegistro, string? Usuario, int Contratos, AutoriaDto? Autoria = null);

public record PlantillaVersionDetalleDto(int Version, DateTime FechaRegistro, string? Usuario, List<ClausulaDto> Clausulas,
    AutoriaDto? Autoria = null);

public record ContratoDescargaDto(int Id, string TipoArchivo, DateTime FechaDescarga, string? Usuario);

/// <summary>Un archivo del contrato firmado (o de una adenda firmada). Las fechas son hora de Lima.</summary>
public record ContratoArchivoDto(
    int Id,
    int? AmpliacionId,
    int? NumeroAdenda,
    string NombreOriginal,
    string ContentType,
    long TamanioBytes,
    string? Observacion,
    string? Usuario,
    DateTime FechaRegistro,
    bool Quitado,
    string? QuitadoPor,
    DateTime? QuitadoEl,
    string? MotivoQuitado);

/// <summary>
/// Lo que se muestra en «Documentos del contrato»: la versión de la plantilla con que se imprime (null si todavía no se
/// fijó: se fija la vigente al imprimirlo) y los archivos firmados.
/// </summary>
public record ContratoDocumentosDto(
    int? PlantillaVersion,
    DateTime? PlantillaFecha,
    string? PlantillaOrigen,
    DateTime? PlantillaFijadaEl,
    int? VersionVigente,
    List<ContratoArchivoDto> Firmados,
    List<ContratoArchivoDto> Quitados,
    int TamanioMaximoMB,
    int MaximoArchivos);

public record QuitarFirmadoDto(string? Motivo);
