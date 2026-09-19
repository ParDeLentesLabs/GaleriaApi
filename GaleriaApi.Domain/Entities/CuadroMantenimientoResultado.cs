using GaleriaApi.Domain.Services;

namespace GaleriaApi.Domain.Entities;

/// <summary>Cuadro de Recibos de Mantenimiento de un mes (FoxPro cuadro_x).</summary>
public sealed class CuadroMantenimientoResultado
{
    public int Mes { get; init; }
    public int Anno { get; init; }
    /// <summary>La fecha de lectura más usada en los cargos del mes.</summary>
    public DateTime? LecturaHasta { get; init; }
    /// <summary>El vencimiento más usado en los cargos del mes («último día de pago»).</summary>
    public DateTime? UltimoDiaPago { get; init; }
    public IReadOnlyList<ConceptoCuadro> Conceptos { get; init; } = [];
    public IReadOnlyList<FilaCuadro> Filas { get; init; } = [];
}

/// <summary>Una columna del cuadro: un concepto del mes (sus códigos equivalentes juntos).</summary>
public sealed class ConceptoCuadro
{
    public string Clave { get; init; } = string.Empty;
    public string? Codigo { get; init; }
    public string Nombre { get; init; } = string.Empty;
}

/// <summary>Un contrato en el cuadro del mes.</summary>
public sealed class FilaCuadro
{
    public int PadronId { get; init; }
    public string Tienda { get; init; } = string.Empty;
    public int Reg { get; init; }
    public string Nombre { get; init; } = string.Empty;
    public string? Piso { get; init; }
    public int? PisoOrden { get; init; }
    public string? Dni { get; init; }
    public string? Ruc { get; init; }
    public int? InquilinoId { get; init; }
    public string? RepresentanteLegal { get; init; }
    public string? Situacion { get; init; }
    public decimal LecturaAnterior { get; init; }
    public decimal LecturaActual { get; init; }
    public decimal Consumo { get; init; }
    public FilaCuadroMantenimiento Calculo { get; init; } = new();
}
