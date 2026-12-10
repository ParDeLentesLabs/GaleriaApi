namespace GaleriaApi.Application.Dtos;

public sealed class InquilinoDto
{
    public int Id { get; init; }
    public int EmpresaId { get; init; }
    public string Nombre { get; init; } = string.Empty;
    public string? Situacion { get; init; }
    public string? Ruc { get; init; }
    public string? Dni { get; init; }
    public string? Ce { get; init; }
    public string? RepresentanteLegal { get; init; }
    public string? Telefono { get; init; }
    public string? Celular { get; init; }
    public string? Fax { get; init; }
    public string? Direccion { get; init; }
    public string? Activo { get; init; }
    public string? Observaciones { get; init; }
    public DateTime FechaCreacion { get; init; }
    public DateTime? FechaModificacion { get; init; }

    /// <summary>Versión de la fila al leerla (S-32): se devuelve al guardar para no pisar el cambio de otra persona.</summary>
    public long? Version { get; init; }
}
