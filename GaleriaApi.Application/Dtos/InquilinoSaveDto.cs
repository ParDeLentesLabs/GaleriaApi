using System.ComponentModel.DataAnnotations;

namespace GaleriaApi.Application.Dtos;

public sealed class InquilinoSaveDto
{
    [Required]
    [MaxLength(200)]
    public string Nombre { get; init; } = string.Empty;

    [MaxLength(20)]
    public string? Situacion { get; init; }

    [MaxLength(20)]
    public string? Ruc { get; init; }

    [MaxLength(20)]
    public string? Dni { get; init; }

    [MaxLength(20)]
    public string? Ce { get; init; }

    [MaxLength(200)]
    public string? RepresentanteLegal { get; init; }

    [MaxLength(50)]
    public string? Telefono { get; init; }

    [MaxLength(50)]
    public string? Celular { get; init; }

    [MaxLength(50)]
    public string? Fax { get; init; }

    [MaxLength(500)]
    public string? Direccion { get; init; }

    [MaxLength(5)]
    public string? Activo { get; init; }

    [MaxLength(1000)]
    public string? Observaciones { get; init; }

    /// <summary>La versión que trajo la ficha al abrirla (S-32). Sin ella se guarda como antes.</summary>
    public long? Version { get; init; }
}
