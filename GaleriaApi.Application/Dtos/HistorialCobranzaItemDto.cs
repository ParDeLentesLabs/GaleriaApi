namespace GaleriaApi.Application.Dtos;

public sealed class HistorialCobranzaItemDto
{
    public int    MovimientoId { get; init; }
    public string? Recibo      { get; init; }
    public DateTime? Fecha     { get; init; }
    public string? Tienda      { get; init; }
    public string? Inquilino   { get; init; }
    public string? Dni         { get; init; }
    public string? Concepto    { get; init; }
    public string? Grupo       { get; init; }
    public decimal Monto       { get; init; }
    public string? Moneda      { get; init; }
    public string? Piso        { get; init; }
    public string? Usuario     { get; init; }
    public bool    Estado      { get; init; }
    public int?    Reg         { get; init; }
    public DateTime? FechaCon  { get; init; }
    public string? HoraCon     { get; init; }
    public decimal? TipoCambio { get; init; }
    /// <summary>Soles entregados por un recibo en dólares (FoxPro: soles dolarizados).</summary>
    public decimal Soles       { get; init; }
    public string? Neg         { get; init; }
}

public sealed class MarcarControlCobranzaDto
{
    [System.ComponentModel.DataAnnotations.Required]
    [System.ComponentModel.DataAnnotations.MinLength(1)]
    public List<int> Ids { get; init; } = [];

    /// <summary>true marca los recibos como revisados; false quita la marca.</summary>
    public bool Marcar { get; init; } = true;
}
