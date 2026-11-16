namespace GaleriaApi.Application.Dtos;

/// <summary>
/// Un recibo de cobro del período con lo que hace falta para cruzar cobros con anulaciones: su importe (con la regla única de ingresos),
/// si está anulado y, si lo está, quién, cuándo y por qué, qué meses pagaba y si esa deuda se volvió a cobrar. Lo arma la consulta;
/// <c>CobrosAnulacionesCalculo</c> lo resume.
/// </summary>
public sealed class ReciboCruceDto
{
    public int MovimientoId { get; init; }
    public string Recibo { get; init; } = string.Empty;
    public DateTime Fecha { get; init; }
    public string Tienda { get; init; } = string.Empty;
    public int? Reg { get; init; }
    public string Grupo { get; init; } = string.Empty;
    public string? Afiliado { get; init; }

    /// <summary>Quién cobró (<c>Movimiento.Usuario</c>).</summary>
    public string Cajero { get; init; } = string.Empty;

    public string Moneda { get; init; } = "SOLES";

    /// <summary>Lo que dice el recibo, en su moneda.</summary>
    public decimal Monto { get; init; }

    /// <summary>Soles que el recibo meterá (o habría metido, si está anulado) a la caja.</summary>
    public decimal IngresoSoles { get; init; }

    public decimal IngresoDolares { get; init; }
    public bool Anulado { get; init; }
    public DateTime? FechaAnulacion { get; init; }
    public DateTime? AnuladoEl { get; init; }
    public string? AnuladoPor { get; init; }
    public string? Motivo { get; init; }

    /// <summary>Meses de las cuotas que pagaba, como «OCTUBRE 2026, NOVIEMBRE 2026».</summary>
    public string? Periodo { get; init; }

    /// <summary>Cuotas a las que el recibo había aplicado pagos.</summary>
    public int Cuotas { get; init; }

    /// <summary>De esas cuotas, las que hoy están cobradas del todo.</summary>
    public int CuotasCobradasDeNuevo { get; init; }

    /// <summary>Recibos vigentes, posteriores a la anulación, que pagaron alguna de esas cuotas.</summary>
    public string? CobradoDeNuevoCon { get; init; }
}

/// <summary>Lo que la consulta trae del período, antes de resumirlo.</summary>
public sealed class CruceDatosDto
{
    public IReadOnlyList<ReciboCruceDto> Recibos { get; init; } = [];

    /// <summary>Anulaciones hechas cada día del período (de cobros de cualquier fecha): día y cantidad.</summary>
    public IReadOnlyList<(DateTime Dia, int Cantidad, int DeCobrosAnteriores)> AnulacionesPorDia { get; init; } = [];
}

/// <summary>Cantidad e importe de un conjunto de recibos, en lo que meten a la caja.</summary>
public sealed record ImporteCajaDto(int Cantidad, decimal Soles, decimal Dolares);

/// <summary>Cobros emitidos, vigentes y anulados de un día, de un concepto o de un cajero.</summary>
public sealed class CruceFilaDto
{
    /// <summary>El día (en «Por día»), el concepto o el cajero.</summary>
    public string Etiqueta { get; init; } = string.Empty;

    public DateTime? Fecha { get; init; }
    public ImporteCajaDto Emitidos { get; init; } = new(0, 0m, 0m);
    public ImporteCajaDto Vigentes { get; init; } = new(0, 0m, 0m);
    public ImporteCajaDto Anulados { get; init; } = new(0, 0m, 0m);

    /// <summary>Anulados sobre emitidos, por cantidad.</summary>
    public decimal PorcentajeAnulado { get; init; }

    /// <summary>Solo en «Por día»: anulaciones HECHAS ese día, de cobros de cualquier fecha.</summary>
    public int AnulacionesDelDia { get; init; }
}

/// <summary>Un cobro anulado del período y qué pasó con su deuda.</summary>
public sealed class CobroAnuladoCruceDto
{
    public int MovimientoId { get; init; }
    public string Recibo { get; init; } = string.Empty;
    public DateTime Fecha { get; init; }
    public DateTime? FechaAnulacion { get; init; }
    public DateTime? AnuladoEl { get; init; }
    public string? AnuladoPor { get; init; }
    public string? Motivo { get; init; }
    public string Tienda { get; init; } = string.Empty;
    public int? Reg { get; init; }
    public string Grupo { get; init; } = string.Empty;
    public string? Afiliado { get; init; }
    public string Cajero { get; init; } = string.Empty;
    public string Moneda { get; init; } = "SOLES";
    public decimal Monto { get; init; }
    public decimal IngresoSoles { get; init; }
    public decimal IngresoDolares { get; init; }
    public string? Periodo { get; init; }
    public int Cuotas { get; init; }
    public int CuotasCobradasDeNuevo { get; init; }

    /// <summary>VUELTO_A_COBRAR (todas sus cuotas se cobraron de nuevo), EN_PARTE (algo se cobró: una cuota completa o un pago a cuenta), SIN_COBRAR o SIN_CUOTAS (no pagaba cuotas: adelanto o contrato sin cuotas).</summary>
    public string EstadoCobro { get; init; } = EstadosCobro.SinCuotas;

    public string? CobradoDeNuevoCon { get; init; }
}

public static class EstadosCobro
{
    public const string VueltoACobrar = "VUELTO_A_COBRAR";
    public const string EnParte = "EN_PARTE";
    public const string SinCobrar = "SIN_COBRAR";
    public const string SinCuotas = "SIN_CUOTAS";
}

/// <summary>
/// Cobros contra anulados de un período: cuánto se cobró, cuánto de eso se anuló, qué anulados volvieron a cobrarse y cuáles siguen
/// sin cobrarse. El período es el de la fecha del recibo; las anulaciones hechas en el período, de cobros de cualquier fecha, van aparte.
/// </summary>
public sealed class CobrosAnulacionesDto
{
    public DateTime Desde { get; init; }
    public DateTime Hasta { get; init; }
    public ImporteCajaDto Emitidos { get; init; } = new(0, 0m, 0m);
    public ImporteCajaDto Vigentes { get; init; } = new(0, 0m, 0m);
    public ImporteCajaDto Anulados { get; init; } = new(0, 0m, 0m);
    public decimal PorcentajeAnulado { get; init; }

    /// <summary>Anulados cuya deuda sigue (del todo o en parte) sin volver a cobrarse.</summary>
    public ImporteCajaDto SinVolverACobrar { get; init; } = new(0, 0m, 0m);

    /// <summary>Anulaciones hechas en el período, de cobros de cualquier fecha.</summary>
    public int AnulacionesHechasEnElPeriodo { get; init; }

    /// <summary>De esas, las de cobros anteriores al período (anulaciones tardías).</summary>
    public int AnulacionesDeCobrosAnteriores { get; init; }

    public IReadOnlyList<CruceFilaDto> PorDia { get; init; } = [];
    public IReadOnlyList<CruceFilaDto> PorConcepto { get; init; } = [];
    public IReadOnlyList<CruceFilaDto> PorCajero { get; init; } = [];
    /// <summary>Cada cobro anulado del período, con su re-cobro; el más reciente primero.</summary>
    public IReadOnlyList<CobroAnuladoCruceDto> RecibosAnulados { get; init; } = [];
}
