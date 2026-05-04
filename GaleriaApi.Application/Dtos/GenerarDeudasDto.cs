using System.ComponentModel.DataAnnotations;

namespace GaleriaApi.Application.Dtos;

public sealed class DeudaLineaDto
{
    [Required]
    [MaxLength(50)]
    public string Tienda { get; init; } = string.Empty;

    public int? Reg { get; init; }

    [MaxLength(100)]
    public string? Piso { get; init; }

    [Required]
    public DateTime FechaVencimiento { get; init; }

    [Required]
    public DateTime Desde { get; init; }

    [Required]
    public DateTime Hasta { get; init; }

    [Required]
    [Range(0.01, double.MaxValue, ErrorMessage = "El importe debe ser mayor a cero.")]
    public decimal Importe { get; init; }

    [Required]
    [MaxLength(2)]
    public string Mes { get; init; } = string.Empty;

    [Required]
    [Range(2000, 2100)]
    public int Anno { get; init; }

    [Required]
    [MaxLength(20)]
    public string Moneda { get; init; } = "SOLES";
}

public sealed class GenerarDeudasDto
{
    [Required]
    [MinLength(1, ErrorMessage = "Debe incluir al menos una línea de deuda.")]
    public List<DeudaLineaDto> Lineas { get; init; } = [];
}
