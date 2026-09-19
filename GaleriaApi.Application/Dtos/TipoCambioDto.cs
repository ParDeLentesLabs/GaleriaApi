namespace GaleriaApi.Application.Dtos;

public sealed class TipoCambioDto
{
    public int TipoCambioId { get; init; }
    public string Fecha { get; init; } = string.Empty;
    public decimal Compra { get; init; }
    public decimal Venta { get; init; }
    public string Moneda { get; init; } = "USD";
    public string Fuente { get; init; } = "SUNAT";
    public DateTime FechaRegistro { get; init; }
}

public sealed class TipoCambioPagedDto
{
    public IReadOnlyList<TipoCambioDto> Items { get; init; } = [];
    public int Total { get; init; }
    public int Pagina { get; init; }
    public int PorPagina { get; init; }
    public int TotalPaginas => PorPagina > 0 ? (int)Math.Ceiling((double)Total / PorPagina) : 0;
}

/// <summary>Tipo de cambio escrito a mano (o corregido) desde la pantalla, como en FoxPro.</summary>
public sealed class TipoCambioManualDto
{
    public string Fecha { get; init; } = string.Empty;
    public decimal Compra { get; init; }
    public decimal Venta { get; init; }
}
