namespace GaleriaApi.Domain.Entities;

public sealed class SituacionActual
{
    public int SituacionActualId { get; set; }
    public int EmpresaId { get; set; }
    public string Tienda { get; set; } = string.Empty;
    public int Reg { get; set; }
    public string Nombre { get; set; } = string.Empty;
    public decimal Area { get; set; }
    public string? Situacion { get; set; }
    public DateTime? FechaInicio { get; set; }
    public DateTime? FechaFin { get; set; }
    public int Meses { get; set; }
    public decimal Mensual { get; set; }
    public decimal TotalSoles { get; set; }
    public decimal TotalDolares { get; set; }
    public decimal ACuenta { get; set; }
    public decimal SaldoSoles { get; set; }
    public decimal SaldoDolares { get; set; }
    public decimal R1 { get; set; }
    public decimal R2 { get; set; }
    public decimal R3 { get; set; }
    public decimal R3Soles { get; set; }
    public decimal R3Dolares { get; set; }
    public int Periodo { get; set; }
    public DateTime? Vencimiento { get; set; }
    public string Estado { get; set; } = string.Empty;
    public DateTime CreatedAt { get; set; }
    public string? Moneda { get; set; }
}
