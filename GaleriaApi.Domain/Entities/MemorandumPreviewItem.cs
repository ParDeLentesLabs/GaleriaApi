namespace GaleriaApi.Domain.Entities;

public sealed class MemorandumPreviewItem
{
    public string Tienda { get; set; } = string.Empty;
    public int Reg { get; set; }
    public string Nombre { get; set; } = string.Empty;
    public decimal Mensual { get; set; }
    public DateTime? FechaInicio { get; set; }
    public DateTime? FechaFin { get; set; }
    public int Meses { get; set; }
    public decimal TotalSoles { get; set; }
    public decimal TotalDolares { get; set; }
    public decimal ACuenta { get; set; }
    public decimal SaldoSoles { get; set; }
    public decimal SaldoDolares { get; set; }
    public string Estado { get; set; } = string.Empty;
    public decimal R1 { get; set; }
    public decimal R2 { get; set; }
    public decimal R3 { get; set; }
    public int Periodo { get; set; }
    public decimal R3Soles { get; set; }
    public decimal R3Dolares { get; set; }
    public decimal Deuda { get; set; }
    public decimal? Xxffinal { get; set; }
}
