namespace GaleriaApi.Application.Dtos;

public sealed record DeudaPendienteDto(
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
