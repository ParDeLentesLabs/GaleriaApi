namespace GaleriaApi.Domain.Entities;

/// <summary>Todo lo que imprime un recibo de cobranza, para volver a imprimirlo igual.</summary>
public sealed class ReciboImpresion
{
    public int MovimientoId { get; set; }
    public string Recibo { get; set; } = string.Empty;
    public DateTime? Fecha { get; set; }
    /// <summary>Hora de Lima en que se grabó el recibo.</summary>
    public DateTime? FechaHora { get; set; }
    public string? Tienda { get; set; }
    public string? Piso { get; set; }
    public string? Inquilino { get; set; }
    public string? Dni { get; set; }
    public string? Ruc { get; set; }
    public string? RepLegal { get; set; }
    public string? Grupo { get; set; }
    public decimal Monto { get; set; }
    public string Moneda { get; set; } = "SOLES";
    public decimal? TipoCambio { get; set; }
    public decimal? Soles { get; set; }
    public string? Obs { get; set; }
    public int? Reg { get; set; }
    public DateTime? FInicio { get; set; }
    public DateTime? FFinal { get; set; }
    public int? NMeses { get; set; }
    public decimal? PagoMensual { get; set; }
    public string? Usuario { get; set; }
    public bool Anulado { get; set; }
    public DateTime? FechaAnulacion { get; set; }
    /// <summary>Meses que pagó (mantenimiento: «SETIEMBRE 2026»).</summary>
    public string? Periodo { get; set; }
    /// <summary>Mantenimiento: lectura del medidor del último mes pagado.</summary>
    public DateTime? LecturaHasta { get; set; }
    /// <summary>Cuándo se aplicó a las cuotas (hora de Lima): marca hasta dónde llega el historial del recibo.</summary>
    public DateTime? FechaPago { get; set; }
    /// <summary>Nota del recibo (P-03).</summary>
    public string? Nota { get; set; }
    /// <summary>Lo que el contrato quedó debiendo en ese concepto después del cobro; null en recibos de antes del 10/12/2026.</summary>
    public decimal? SaldoQueda { get; set; }
    /// <summary>Lo que pagó, cuota por cuota (P-03).</summary>
    public List<ReciboImpresionLinea> Detalle { get; } = [];
}

/// <summary>Una cuota que pagó el recibo: su mes, su concepto y lo que se le aplicó.</summary>
public sealed record ReciboImpresionLinea(int? Mes, int? Anno, string Concepto, decimal Monto);
