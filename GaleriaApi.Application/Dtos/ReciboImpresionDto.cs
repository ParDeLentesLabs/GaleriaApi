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
}
