namespace GaleriaApi.Application.Dtos;

/// <summary>
/// Cuota pendiente de cobro. <c>Monto</c> es el importe de la cuota, <c>Pagado</c> lo ya
/// cobrado en pagos parciales previos y <c>Saldo</c> lo que falta.
/// </summary>
public sealed record DeudaPendienteDto(
    int MovimientoId,
    DateTime Fecha,
    DateTime? FInicio,
    DateTime? FFinal,
    decimal? MontoS,
    decimal? MontoD,
    string Moneda,
    int? Mes,
    int? Anno,
    decimal Monto,
    decimal Pagado,
    decimal Saldo,
    /// <summary>De qué es la cuota: ALQUILER, MANTENIMIENTO, ENERGIA ELECTRICA…</summary>
    string Concepto = "",
    /// <summary>CO-9: ya pasó su fecha de vencimiento.</summary>
    bool Vencida = false
);
