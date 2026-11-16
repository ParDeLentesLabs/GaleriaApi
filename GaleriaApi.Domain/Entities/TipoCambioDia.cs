namespace GaleriaApi.Domain.Entities;

/// <summary>
/// El tipo de cambio que la oficina escribe cada día y con el que se convierten los cobros en
/// dólares. Cada corrección guarda su propia fila: la última de la fecha es la vigente y las
/// anteriores quedan como histórico, para poder rehacer una conversión mucho después.
/// </summary>
public sealed class TipoCambioDia
{
    public int TipoCambioDiaId { get; init; }
    public int EmpresaId { get; init; }
    public DateTime Fecha { get; init; }
    public decimal Valor { get; init; }
    public bool Vigente { get; init; }
    public string? Usuario { get; init; }
    public string? Observacion { get; init; }
    public DateTime FechaRegistro { get; init; }
}
