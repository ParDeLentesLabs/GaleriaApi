namespace GaleriaApi.Domain.Entities;

/// <summary>
/// Monto que se aplica a una cuota concreta dentro de un cobro.
/// Permite pagar una cuota parcialmente (p. ej. 500 de una cuota de 1000).
/// </summary>
public sealed record PagoCuotaAsignacion(int CuotaId, decimal Monto);

/// <summary>Un pago aplicado a una cuota (fila de dbo.PagoCuota).</summary>
public sealed record CuotaPago(
    string? Recibo,
    DateTime Fecha,
    decimal Monto,
    string? Usuario
);

/// <summary>
/// Estado de una cuota generada: cuánto se le ha pagado, cuánto falta y con qué recibos.
/// </summary>
public sealed record CuotaEstado(
    int MovimientoId,
    DateTime Fecha,
    DateTime? FInicio,
    DateTime? FFinal,
    int? Mes,
    int? Anno,
    string Moneda,
    decimal Monto,
    decimal Pagado,
    bool Cancelada,
    string? Recibo,
    IReadOnlyList<CuotaPago> Pagos
)
{
    /// <summary>Lo que falta pagar de la cuota (nunca negativo).</summary>
    public decimal Saldo => Math.Max(0m, Monto - Pagado);

    /// <summary>Pagada en parte pero no cancelada.</summary>
    public bool EsParcial => Pagado > 0m && Saldo > 0m;
}
