namespace GaleriaApi.Domain.Entities;

public sealed class Movimiento
{
    public int MovimientoId { get; set; }
    public string? Recibo { get; set; }
    public DateTime? Fecha { get; set; }
    public string? Op { get; set; }
    public string? DNI { get; set; }
    public string? Afiliado { get; set; }
    public string? Concepto { get; set; }
    public string? Codigo { get; set; }
    public string? Obs { get; set; }
    public decimal? MontoS { get; set; }
    public decimal? MontoD { get; set; }
    public decimal? TC { get; set; }
    public decimal? Soles { get; set; }
    public string? Moneda { get; set; }
    public string? Grupo { get; set; }
    public int? Reg { get; set; }
    public string? Piso { get; set; }
    public DateTime? FInicio { get; set; }
    public DateTime? FFinal { get; set; }
    public string? Usuario { get; set; }
    public int EmpresaId { get; set; }
    public bool Estado { get; set; }
    public DateTime FechaCreacion { get; set; }
}
