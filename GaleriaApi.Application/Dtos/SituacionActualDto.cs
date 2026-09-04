namespace GaleriaApi.Application.Dtos;

public sealed class SituacionActualDto
{
    public int Id { get; init; }
    public int EmpresaId { get; init; }
    public string Tienda { get; init; } = string.Empty;
    public int Reg { get; init; }
    public string Nombre { get; init; } = string.Empty;
    public decimal Area { get; init; }
    public string? Situacion { get; init; }
    public DateTime? FechaInicio { get; init; }
    public DateTime? FechaFin { get; init; }
    public int Meses { get; init; }
    public decimal Mensual { get; init; }
    public decimal TotalSoles { get; init; }
    public decimal TotalDolares { get; init; }
    public decimal ACuenta { get; init; }
    public decimal SaldoSoles { get; init; }
    public decimal SaldoDolares { get; init; }
    public decimal R1 { get; init; }
    public decimal R2 { get; init; }
    public decimal R3 { get; init; }
    public decimal R3Soles { get; init; }
    public decimal R3Dolares { get; init; }
    public int Periodo { get; init; }
    public DateTime? Vencimiento { get; init; }
    public string Estado { get; init; } = string.Empty;
    public DateTime CreatedAt { get; init; }
    public string? Moneda { get; init; }
}
