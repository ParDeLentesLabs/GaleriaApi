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
    // En decimal: double.MaxValue no cabe en un decimal. Límites en cultura invariante para que
    // «0.01» se lea igual en un servidor con coma decimal.
    [Range(typeof(decimal), "0.01", "79228162514264337593543950335",
        ParseLimitsInInvariantCulture = true, ConvertValueInInvariantCulture = true,
        ErrorMessage = "El importe debe ser mayor a cero.")]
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
    [Required] [MaxLength(20)]  public string TiendaDe        { get; init; } = string.Empty;
    [Required] [MaxLength(20)]  public string TiendaA         { get; init; } = string.Empty;
    [Required] [Range(1, 12)]   public int    Mes              { get; init; }
    [Required] [Range(2000,2100)] public int  Anno             { get; init; }
    [Required]
    [Range(typeof(decimal), "0.01", "79228162514264337593543950335",
        ParseLimitsInInvariantCulture = true, ConvertValueInInvariantCulture = true,
        ErrorMessage = "El monto debe ser mayor a cero.")]
    public decimal Monto { get; init; }
    [Required] [MaxLength(20)]  public string Moneda           { get; init; } = "SOLES";
    [Required]                  public DateTime FechaEmision   { get; init; }
    [Required]                  public DateTime FechaVencimiento { get; init; }
    [MaxLength(200)]            public string? Obs             { get; init; }
}

/// <summary>Concepto de cobro (Tc E) y si se puede generar en Deudas Varias, con el motivo si no.</summary>
public sealed class ConceptoDeudaVariaDto
{
    public string  Codigo      { get; init; } = string.Empty;
    public string  Descripcion { get; init; } = string.Empty;
    public string  Grupo       { get; init; } = string.Empty;
    public bool    Admitido    { get; init; }
    public string? Motivo      { get; init; }
}

/// <summary>Tienda del rango, como la lista (BROWSE) que FoxPro mostraba antes de grabar.</summary>
public sealed class TiendaDeudaVariaDto
{
    public string  Puesto     { get; init; } = string.Empty;
    public int     Reg        { get; init; }
    public string  Piso       { get; init; } = string.Empty;
    public string  Nombre     { get; init; } = string.Empty;
    /// <summary>La tienda ya tiene el cargo de ese concepto en el mes: se omitirá.</summary>
    public bool    YaGenerada { get; init; }
    public string? ReciboMes  { get; init; }
}

public sealed class DeudaVariaLineaDto
{
    public string  Puesto { get; init; } = string.Empty;
    public decimal Monto  { get; init; }
    /// <summary>GENERADA o DUPLICADA.</summary>
    public string  Estado { get; init; } = string.Empty;
    public string  Recibo { get; init; } = string.Empty;
}

public sealed class DeudasVariasResultadoDto
{
    public int Insertadas { get; init; }
    public int Omitidas   { get; init; }
    public List<DeudaVariaLineaDto> Detalle { get; init; } = [];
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

    /// <summary>Cuota de Cobranza del cargo (null si el cargo no tiene cuota).</summary>
    public int?    CuotaId     { get; init; }
    public decimal MontoCuota  { get; init; }
    public decimal Pagado      { get; init; }
    public decimal Descontado  { get; init; }
    public string? ReciboCan   { get; init; }
    /// <summary>PENDIENTE, SIN_CUOTA, COBRADA, A_CUENTA o CON_DESCUENTO.</summary>
    public string  EstadoCobro { get; init; } = string.Empty;
    public bool    Eliminable  { get; init; }
}

public sealed class EliminarCtaCteDto
{
    [Required] [MinLength(1)] public List<int> Ids { get; init; } = [];
}

public sealed class EliminarCtaCteResultadoDto
{
    public int     Eliminados       { get; init; }
    public int     CuotasEliminadas { get; init; }
    public decimal SaldoRevertido   { get; init; }
}

/// <summary>Cuota de alquiler de un contrato, con lo cobrado y descontado.</summary>
public sealed class CuotaAlquilerDto
{
    public int       Id               { get; init; }
    public string    Tienda           { get; init; } = string.Empty;
    public int?      Reg              { get; init; }
    public int?      Mes              { get; init; }
    public int?      Anno             { get; init; }
    public DateTime? FechaVencimiento { get; init; }
    public DateTime? Desde            { get; init; }
    public DateTime? Hasta            { get; init; }
    public string    Moneda           { get; init; } = "SOLES";
    public decimal   Importe          { get; init; }
    public decimal   Pagado           { get; init; }
    public decimal   Descontado       { get; init; }
    public string?   Recibo           { get; init; }
    /// <summary>PENDIENTE, A_CUENTA, CON_DESCUENTO o COBRADA.</summary>
    public string    EstadoCobro      { get; init; } = string.Empty;
    /// <summary>Solo las pendientes (sin cobros ni descuento) se corrigen o se borran.</summary>
    public bool      Modificable      { get; init; }
}

public sealed class CuotaAlquilerCambioDto
{
    [Range(1, int.MaxValue)] public int Id { get; init; }

    // Movimiento.MontoS/MontoD son decimal(8,2).
    [Range(0.01, 999999.99, ErrorMessage = "El importe debe estar entre 0.01 y 999,999.99.")]
    public decimal Importe { get; init; }

    [Required] [MaxLength(20)] public string Moneda { get; init; } = "SOLES";

    [Required] public DateTime FechaVencimiento { get; init; }
}

public sealed class ModificarCuotasAlquilerDto
{
    [Required] [MinLength(1)] public List<CuotaAlquilerCambioDto> Cuotas { get; init; } = [];
}

public sealed class EliminarCuotasAlquilerDto
{
    [Required] [MinLength(1)] public List<int> Ids { get; init; } = [];
}
