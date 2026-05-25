namespace GaleriaApi.Application.Dtos;

public sealed class SobreDto
{
    public string? Dni { get; init; }
    public string? Ruc { get; init; }
    public string? RepresentanteLegal { get; init; }
    public DateTime? FechaInicio { get; init; }
    public DateTime? FechaFin { get; init; }
    public string? Moneda { get; init; }
    public decimal? PagoMensual { get; init; }
    public decimal? NumeroMeses { get; init; }
    public IReadOnlyList<EstadoCuentaLineaDto> Cobros { get; init; } = [];
}
