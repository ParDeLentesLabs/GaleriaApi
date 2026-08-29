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
    int? Anno
);
