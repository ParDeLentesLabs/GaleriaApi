namespace GaleriaApi.Application.Dtos;

/// <summary>
/// Un recibo de cobranza para reimprimirlo. Los nombres son los que usa el modal del recibo en la
/// web (numero, inquilino, repLegal, nMeses...), así sirve tal cual para imprimirlo otra vez.
/// </summary>
public sealed class ReciboImpresionDto
{
    public int MovimientoId { get; init; }
    public string Numero { get; init; } = string.Empty;
    /// <summary>Fecha del recibo con la hora de Lima en que se grabó.</summary>
    public DateTime? Fecha { get; init; }
    public string? Hora { get; init; }
    public string? Tienda { get; init; }
    public string? Piso { get; init; }
    public string? Inquilino { get; init; }
    public string? Dni { get; init; }
    public string? Ruc { get; init; }
    public string? RepLegal { get; init; }
    public string? Grupo { get; init; }
    public decimal Monto { get; init; }
    public string Moneda { get; init; } = "SOLES";
    public decimal? TipoCambio { get; init; }
    public decimal? Soles { get; init; }
    public string? Obs { get; init; }
    public int? Reg { get; init; }
    public DateTime? FInicio { get; init; }
    public DateTime? FFinal { get; init; }
    public int? NMeses { get; init; }
    public decimal? PagoMensual { get; init; }
    public string? Usuario { get; init; }
    public bool Anulado { get; init; }
    public DateTime? FechaAnulacion { get; init; }
    public string? Periodo { get; init; }
    public DateTime? LecturaHasta { get; init; }
    /// <summary>Cuándo se aplicó a las cuotas (hora de Lima): el historial impreso llega hasta ahí.</summary>
    public DateTime? FechaPago { get; init; }

    /// <summary>Nota del recibo (P-03).</summary>
    public string? Nota { get; init; }

    /// <summary>Lo que el contrato quedó debiendo en ese concepto después del cobro (null en recibos anteriores).</summary>
    public decimal? SaldoQueda { get; init; }

    /// <summary>true si el cobro dejó el concepto sin deuda: el recibo dice CANCELADO, como FoxPro.</summary>
    public bool? Cancelado { get; init; }

    /// <summary>Lo que pagó, cuota por cuota: mes, concepto e importe.</summary>
    public IReadOnlyList<ReciboImpresionLineaDto> Detalle { get; init; } = [];
}

public sealed record ReciboImpresionLineaDto(int? Mes, int? Anno, string Concepto, decimal Monto);
