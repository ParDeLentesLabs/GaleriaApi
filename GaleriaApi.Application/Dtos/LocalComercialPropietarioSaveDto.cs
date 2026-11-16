using System.ComponentModel.DataAnnotations;

namespace GaleriaApi.Application.Dtos;

public sealed class LocalComercialPropietarioSaveDto
{
    [MaxLength(10)]
    public string? TipoPersona { get; init; }

    [MaxLength(200)]
    public string? RazonSocial { get; init; }

    [MaxLength(20)]
    public string? Ruc { get; init; }

    [MaxLength(20)]
    public string? Dni { get; init; }

    [MaxLength(200)]
    public string? RepresentanteLegal { get; init; }

    [MaxLength(50)]
    public string? Telefono { get; init; }

    [MaxLength(50)]
    public string? Celular { get; init; }

    [MaxLength(500)]
    public string? Direccion { get; init; }

    public int Orden { get; init; } = 1;
}
