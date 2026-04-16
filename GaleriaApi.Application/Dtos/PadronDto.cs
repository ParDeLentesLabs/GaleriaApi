namespace GaleriaApi.Application.Dtos;

public sealed class PadronDto
{
    public int Id { get; init; }
    public int EmpresaId { get; init; }
    public string Puesto { get; init; } = string.Empty;
    public int? Reg { get; init; }
    public string? Piso { get; init; }
    public string Nombre { get; init; } = string.Empty;
    public string? Situacion { get; init; }
    public string? Ruc { get; init; }
    public string? Dni { get; init; }
    public string? RepresentanteLegal { get; init; }
    public string? Telefono { get; init; }
    public string? CancelaAlquiler { get; init; }
    public string? CancelaMantenimiento { get; init; }
    public string? Upe { get; init; }
    public bool Activo { get; init; }
}
