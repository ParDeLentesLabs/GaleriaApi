namespace GaleriaApi.Domain.Entities;

public class ClausulaContrato
{
    public string Numero { get; set; } = string.Empty;   // "PRIMERO", "SEGUNDO", …
    public string Cuerpo { get; set; } = string.Empty;
}

public class PlantillaContrato
{
    public int Id { get; set; }
    public int EmpresaId { get; set; }
    public List<ClausulaContrato> Clausulas { get; set; } = [];
    public DateTime FechaModificacion { get; set; }
    public string? ModificadoPor { get; set; }
}

/// <summary>
/// Una versión guardada de la plantilla (dbo.PlantillaContratoVersion). No se edita ni se borra: cada cambio de la plantilla
/// deja una versión nueva y los contratos ya registrados siguen con la suya.
/// </summary>
public class PlantillaContratoVersion
{
    public int Id { get; set; }
    public int EmpresaId { get; set; }
    public int Version { get; set; }
    public List<ClausulaContrato> Clausulas { get; set; } = [];
    public string? Usuario { get; set; }
    /// <summary>Hora de Lima.</summary>
    public DateTime FechaRegistro { get; set; }
    /// <summary>Contratos que se imprimen con esta versión (solo en el listado).</summary>
    public int Contratos { get; set; }
}

/// <summary>La versión de la plantilla con que se imprime un contrato y desde cuándo la tiene (dbo.ContratoPlantilla).</summary>
public sealed record PlantillaDeContrato(PlantillaContratoVersion Version, string Origen, DateTime FechaRegistro);

/// <summary>El contrato (o una adenda) firmado a mano y escaneado (dbo.ContratoArchivo).</summary>
public class ContratoArchivo
{
    public int Id { get; set; }
    public int EmpresaId { get; set; }
    public int PadronId { get; set; }
    public int? ContratoAmpliacionId { get; set; }
    public int? NumeroAdenda { get; set; }
    public string NombreOriginal { get; set; } = string.Empty;
    public string ContentType { get; set; } = string.Empty;
    public long TamanioBytes { get; set; }
    public string RutaRelativa { get; set; } = string.Empty;
    public string? Observacion { get; set; }
    public string? Usuario { get; set; }
    public int? UsuarioId { get; set; }
    /// <summary>Hora de Lima.</summary>
    public DateTime FechaRegistro { get; set; }
    public bool Quitado { get; set; }
    public string? QuitadoPor { get; set; }
    public DateTime? QuitadoEl { get; set; }
    public string? MotivoQuitado { get; set; }
}
