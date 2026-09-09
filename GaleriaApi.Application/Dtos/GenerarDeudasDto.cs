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

public sealed class GenerarDeudasVariasDto
{
    [Required] [MaxLength(10)]  public string CConcepto       { get; init; } = string.Empty;
    [Required] [MaxLength(60)]  public string Concepto        { get; init; } = string.Empty;
    [Required] [MaxLength(10)]  public string TiendaDe        { get; init; } = string.Empty;
    [Required] [MaxLength(10)]  public string TiendaA         { get; init; } = string.Empty;
    [Required]                  public int    Mes              { get; init; }
    [Required] [Range(2000,2100)] public int  Anno             { get; init; }
    [Required] [Range(0.01, double.MaxValue)] public decimal Monto { get; init; }
    [Required] [MaxLength(20)]  public string Moneda           { get; init; } = "SOLES";
    [Required]                  public DateTime FechaEmision   { get; init; }
    [Required]                  public DateTime FechaVencimiento { get; init; }
    [MaxLength(200)]            public string? Obs             { get; init; }
}

public sealed class ArbitrioLineaDto
{
    [Required] [MaxLength(10)] public string  Puesto { get; init; } = string.Empty;
    public int     Reg   { get; init; }
    [MaxLength(60)] public string? Piso  { get; init; }
    [Required] [Range(0.01, double.MaxValue)] public decimal Monto { get; init; }
}

public sealed class GenerarArbitriosDto
{
    [Required] public int     Mes               { get; init; }
    [Required] [Range(2000,2100)] public int Anno { get; init; }
    [Required] public DateTime FechaEmision      { get; init; }
    [Required] public DateTime FechaVencimiento  { get; init; }
    [Required] public int     NumeroInicial      { get; init; }
    [Required] [MinLength(1)] public List<ArbitrioLineaDto> Lineas { get; init; } = [];
}

public sealed class CtaCteFilaDto
{
    public int     Id        { get; init; }
    public string  Recibo    { get; init; } = string.Empty;
    public string  Puesto    { get; init; } = string.Empty;
    public string? Nombre    { get; init; }
    public int?    Reg       { get; init; }
    public string? Piso      { get; init; }
    public string? Grupo     { get; init; }
    public string? CConcepto { get; init; }
    public string? Concepto  { get; init; }
    public string? Mes       { get; init; }
    public int?    Anno      { get; init; }
    public decimal MontoD    { get; init; }
    public string? Moneda    { get; init; }
}

public sealed class EliminarCtaCteDto
{
    [Required] [MinLength(1)] public List<int> Ids { get; init; } = [];
}
