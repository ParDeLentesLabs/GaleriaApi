using System.ComponentModel.DataAnnotations;

namespace GaleriaApi.Application.Dtos;

public sealed class PisoCreateRequestDto
{
    [Required]
    [StringLength(200)]
    public string Nombre { get; init; } = string.Empty;

    [Range(-100, 200)]
    public int Numero { get; init; }

    [StringLength(1000)]
    public string? Descripcion { get; init; }

    public bool? Activo { get; init; }
}
