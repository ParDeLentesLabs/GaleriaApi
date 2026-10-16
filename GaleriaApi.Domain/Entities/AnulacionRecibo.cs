namespace GaleriaApi.Domain.Entities;

/// <summary>Una cuota que un recibo pagó (o pagó en parte) y que vuelve a deberse si el recibo se anula.</summary>
/// <param name="Aplicado">Lo que ese recibo le aplicó, en la moneda de la cuota.</param>
/// <param name="OtrosPagos">Lo que otros recibos vigentes le aplicaron: esa parte no se deshace.</param>
public sealed record CuotaDeRecibo(int CuotaId, int? Mes, int? Anno, string Moneda, decimal Importe, decimal Aplicado, decimal OtrosPagos);

/// <summary>
/// Lo que hay que saber de un recibo antes de anularlo: qué cuotas había pagado, por cuánto y si ya estaba anulado. Lo arma el
/// repositorio con consultas; las reglas y el texto para quien opera están en <c>ReglasAnulacionRecibo</c>.
/// </summary>
public sealed class ResumenAnulacionRecibo
{
    public int MovimientoId { get; init; }
    public string Recibo { get; init; } = string.Empty;

    /// <summary>I = recibo de cobranza, EC = egreso de caja.</summary>
    public string Op { get; init; } = "I";

    public string Tienda { get; init; } = string.Empty;
    public int? Reg { get; init; }
    public string Grupo { get; init; } = string.Empty;
    public string? Inquilino { get; init; }
    public DateTime? Fecha { get; init; }

    /// <summary>Importe del recibo en su moneda.</summary>
    public decimal Monto { get; init; }

    public string Moneda { get; init; } = "SOLES";

    /// <summary>Soles que entregó el inquilino por un recibo en dólares (la caja los recibió en soles).</summary>
    public decimal? Soles { get; init; }

    public string? Cajero { get; init; }
    public bool YaAnulado { get; init; }
    public DateTime? FechaAnulacion { get; init; }

    /// <summary>Las cuotas a las que el recibo tiene aplicado un pago vigente.</summary>
    public IReadOnlyList<CuotaDeRecibo> Cuotas { get; init; } = [];
}

/// <summary>Lo que quedó hecho al anular un recibo: para el mensaje y para el registro.</summary>
/// <param name="CuotasReabiertas">Cuotas que estaban cerradas y vuelven a deberse.</param>
/// <param name="PagosAnulados">Pagos a cuota que el recibo había aplicado.</param>
public sealed record AnulacionRecibo(Movimiento Recibo, int CuotasReabiertas, int PagosAnulados);

/// <summary>Un recibo anulado de un contrato, con su registro (quién, cuándo y por qué) si lo tiene.</summary>
public sealed class ReciboAnuladoContrato
{
    public int MovimientoId { get; init; }
    public string Recibo { get; init; } = string.Empty;
    public string Op { get; init; } = "I";
    public string Grupo { get; init; } = string.Empty;
    public string? Concepto { get; init; }
    public int? Reg { get; init; }

    /// <summary>Día del cobro.</summary>
    public DateTime? Fecha { get; init; }

    /// <summary>Día en que se anuló (el de Lima).</summary>
    public DateTime? FechaAnulacion { get; init; }

    /// <summary>Fecha y hora de Lima en que se anuló; solo la tienen los anulados desde que se lleva el registro.</summary>
    public DateTime? AnuladoEl { get; init; }

    public string? AnuladoPor { get; init; }
    public string? Motivo { get; init; }
    public string Moneda { get; init; } = "SOLES";

    /// <summary>Importe del recibo en su moneda.</summary>
    public decimal Monto { get; init; }

    public decimal? Soles { get; init; }
    public string? Cajero { get; init; }

    /// <summary>Meses de las cuotas que pagaba, como «OCTUBRE 2026, NOVIEMBRE 2026».</summary>
    public string? Periodo { get; init; }

    public int? CuotasReabiertas { get; init; }
}
