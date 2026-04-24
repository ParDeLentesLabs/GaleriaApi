namespace GaleriaApi.Application.Dtos;

public sealed class MemorandumPreviewItemDto
{
    public string Tienda { get; init; } = string.Empty;
    public int Reg { get; init; }
    public string Nombre { get; init; } = string.Empty;
    public decimal Mensual { get; init; }
    public DateTime? FechaInicio { get; init; }
    public DateTime? FechaFin { get; init; }
    public int Meses { get; init; }
    public decimal TotalSoles { get; init; }
    public decimal TotalDolares { get; init; }
    public decimal ACuenta { get; init; }
    public decimal SaldoSoles { get; init; }
    public decimal SaldoDolares { get; init; }
    public string Estado { get; init; } = string.Empty;
    public decimal R1 { get; init; }
    public decimal R2 { get; init; }
    public decimal R3 { get; init; }
    public int Periodo { get; init; }
    public decimal R3Soles { get; init; }
    public decimal R3Dolares { get; init; }
    public decimal Deuda { get; init; }
    public decimal? Xxffinal { get; init; }
}
