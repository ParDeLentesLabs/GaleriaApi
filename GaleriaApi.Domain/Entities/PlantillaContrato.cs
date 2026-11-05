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

    // Quién la guardó y desde dónde (migración 042; null en las versiones de antes y en la que arma el sistema).
    public int? UsuarioId { get; set; }
    public string? Rol { get; set; }
    public string? Ip { get; set; }
    public string? Navegador { get; set; }
    public string? EquipoNombre { get; set; }
    public string? EquipoId { get; set; }
}

/// <summary>
/// Quién hace un cambio y desde dónde: el usuario de la sesión, su rol, la IP con que llegó el pedido (la pública de la
/// oficina o del celular, la que ve el servidor), el navegador y el equipo. El nombre del equipo lo pone la persona en ese
/// navegador (el navegador no deja leer el nombre de la PC ni su IP interna); el identificador lo crea el sistema la primera
/// vez y distingue un equipo de otro aunque compartan la IP.
/// </summary>
public sealed record AutoriaCambio(
    int? UsuarioId, string? Usuario, string? Rol, string? Ip, string? Navegador, string? EquipoNombre, string? EquipoId)
{
    /// <summary>Lo que arma el sistema solo (la versión 1 de una galería sin versiones).</summary>
    public static AutoriaCambio DelSistema(string usuario) => new(null, usuario, null, null, null, null, null);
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
