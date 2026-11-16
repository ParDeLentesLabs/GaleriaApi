namespace GaleriaApi.Application.Dtos;

/// <summary>Un pago aplicado a una cuota.</summary>
public sealed record CuotaPagoDto(
    string? Recibo,
    DateTime Fecha,
    decimal Monto,
    string? Usuario
);

/// <summary>
/// Estado de una cuota del contrato: importe, cuánto se pagó, cuánto falta y con qué recibos.
/// Es lo que se imprime como historial en la copia del cliente.
/// </summary>
public sealed record CuotaEstadoDto(
    int MovimientoId,
    DateTime Fecha,
    DateTime? FInicio,
    DateTime? FFinal,
    int? Mes,
    int? Anno,
    string Moneda,
    decimal Monto,
    decimal Pagado,
    decimal Saldo,
    bool Cancelada,
    bool EsParcial,
    string? Recibo,
    IReadOnlyList<CuotaPagoDto> Pagos
);
