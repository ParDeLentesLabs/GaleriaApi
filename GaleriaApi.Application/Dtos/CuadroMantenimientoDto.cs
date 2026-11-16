namespace GaleriaApi.Application.Dtos;

/// <summary>Cuadro de Recibos de Mantenimiento de un mes.</summary>
public sealed class CuadroMantenimientoDto
{
    public int Mes { get; init; }
    public int Anno { get; init; }
    /// <summary>«SETIEMBRE 2026».</summary>
    public string Periodo { get; init; } = string.Empty;
    public DateTime? LecturaHasta { get; init; }
    public DateTime? UltimoDiaPago { get; init; }
    /// <summary>El día siguiente al último día de pago, como el aviso de FoxPro.</summary>
    public DateTime? CorteLuz { get; init; }
    /// <summary>Soles por kW (dbo.Constantes «LUZ»): la columna S/. del cuadro de FoxPro.</summary>
    public decimal FactorLuz { get; init; }
    public IReadOnlyList<ConceptoCuadroDto> Conceptos { get; init; } = [];
    public IReadOnlyList<FilaCuadroDto> Filas { get; init; } = [];
}

public sealed class ConceptoCuadroDto
{
    public string Clave { get; init; } = string.Empty;
    public string? Codigo { get; init; }
    public string Nombre { get; init; } = string.Empty;
}

public sealed class FilaCuadroDto
{
    public int PadronId { get; init; }
    public string Tienda { get; init; } = string.Empty;
    public int Reg { get; init; }
    public string Nombre { get; init; } = string.Empty;
    public string? Piso { get; init; }
    public int? PisoOrden { get; init; }
    public string? Dni { get; init; }
    public string? Ruc { get; init; }
    public string? RepresentanteLegal { get; init; }
    public string? Situacion { get; init; }
    public decimal LecturaAnterior { get; init; }
    public decimal LecturaActual { get; init; }
    public decimal Consumo { get; init; }
    /// <summary>Cargos del mes por columna (clave de <see cref="ConceptoCuadroDto"/>).</summary>
    public IReadOnlyDictionary<string, decimal> Montos { get; init; } = new Dictionary<string, decimal>();
    public decimal TotalMes { get; init; }
    public decimal CargosAnteriores { get; init; }
    public decimal TotalDeuda { get; init; }
    public decimal Cobrado { get; init; }
    public decimal Descuento { get; init; }
    public decimal SaldoAnterior { get; init; }
    public decimal SaldoMes { get; init; }
    public decimal PorCobrar { get; init; }
    public DateTime? UltimoDiaPago { get; init; }
    public DateTime? CorteLuz { get; init; }
    public DateTime? LecturaHasta { get; init; }
    public bool TieneCargoMes { get; init; }
}
