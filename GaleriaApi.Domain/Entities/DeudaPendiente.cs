namespace GaleriaApi.Domain.Entities;

public sealed record DeudaPendiente(
    int MovimientoId,
    DateTime Fecha,
    DateTime? FInicio,
    DateTime? FFinal,
    decimal? MontoS,
    decimal? MontoD,
    string Moneda,
    int? Mes,
    int? Anno,
    // Monto de la cuota en su moneda y cuánto se ha pagado ya (pagos parciales).
    decimal Monto = 0m,
    decimal Pagado = 0m,
    // De qué es la cuota. En mantenimiento conviven mantenimiento, energía y agua
    // del mismo mes, y sin esto las tres se ven iguales en la lista de cobro.
    string Concepto = "",
    // CO-9: si ya pasó su fecha de vencimiento (la misma regla de Deudores y de la Situación Actual).
    bool Vencida = false
)
{
    /// <summary>Lo que falta cobrar de esta cuota.</summary>
    public decimal Saldo => Math.Max(0m, Monto - Pagado);
}
