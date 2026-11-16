namespace GaleriaApi.Application.Dtos;

/// <summary>Una cuota que el recibo había pagado y que vuelve a deberse si se anula.</summary>
/// <param name="Periodo">«Oct 2026», como se dice en pantalla.</param>
/// <param name="Aplicado">Lo que ese recibo le había aplicado.</param>
/// <param name="OtrosPagos">Lo que otros recibos vigentes le aplicaron: esa parte no se deshace.</param>
public sealed record CuotaDeReciboDto(int CuotaId, int? Mes, int? Anno, string Periodo, string Moneda, decimal Importe, decimal Aplicado, decimal OtrosPagos);

/// <summary>
/// Lo que pasaría si se anula un recibo, antes de hacerlo: si se puede, qué cuotas vuelven a deberse y qué le pasa a la caja de su día.
/// Los textos (<see cref="Efectos"/>, <see cref="Impedimentos"/>) ya vienen en palabras de mostrador.
/// </summary>
public sealed class ResumenAnulacionReciboDto
{
    public string Recibo { get; init; } = string.Empty;

    /// <summary>I = recibo de cobranza, EC = egreso de caja.</summary>
    public string Op { get; init; } = "I";

    public string Tienda { get; init; } = string.Empty;
    public int? Reg { get; init; }
    public string Grupo { get; init; } = string.Empty;
    public string? Inquilino { get; init; }
    public DateTime? Fecha { get; init; }
    public decimal Monto { get; init; }
    public string Moneda { get; init; } = "SOLES";
    public string? Cajero { get; init; }

    /// <summary>El recibo es de un día anterior a hoy (el de Lima): conviene avisar a quien controla esa caja.</summary>
    public bool OtroDia { get; init; }

    public bool PuedeAnular { get; init; }
    public IReadOnlyList<string> Impedimentos { get; init; } = [];
    public IReadOnlyList<string> Efectos { get; init; } = [];
    public IReadOnlyList<CuotaDeReciboDto> Cuotas { get; init; } = [];
}

/// <summary>Un recibo de cobro anulado de un contrato, con quién, cuándo y por qué lo anuló (si quedó registrado).</summary>
public sealed class ReciboAnuladoContratoDto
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

    /// <summary>Fecha y hora de Lima de la anulación; solo la tienen los anulados desde que se lleva el registro.</summary>
    public DateTime? AnuladoEl { get; init; }

    public string? AnuladoPor { get; init; }
    public string? Motivo { get; init; }
    public string Moneda { get; init; } = "SOLES";
    public decimal Monto { get; init; }

    /// <summary>Soles que entregó el inquilino por un recibo en dólares.</summary>
    public decimal? Soles { get; init; }

    public string? Cajero { get; init; }

    /// <summary>Meses de las cuotas que pagaba, como «OCTUBRE 2026, NOVIEMBRE 2026».</summary>
    public string? Periodo { get; init; }

    public int? CuotasReabiertas { get; init; }
}
