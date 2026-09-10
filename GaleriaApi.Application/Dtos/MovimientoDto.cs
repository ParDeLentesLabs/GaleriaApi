namespace GaleriaApi.Application.Dtos;

public sealed class MovimientoDto
{
    public int Id { get; init; }
    public string? Recibo { get; init; }
    public DateTime? Fecha { get; init; }
    public string? Op { get; init; }
    public string? Concepto { get; init; }
    public string? Grupo { get; init; }
    public decimal? MontoS { get; init; }
    public decimal? MontoD { get; init; }
    public string? Moneda { get; init; }
    public decimal? TC { get; init; }
    public string? Afiliado { get; init; }

    /// <summary>Tienda del movimiento. Anulacion de Recibos la mostraba vacia al buscar
    /// por numero de recibo: el repositorio la traia, pero el DTO no la exponia.</summary>
    public string? Codigo { get; init; }

    public string? Piso { get; init; }
    public string? DNI { get; init; }
    public int? Reg { get; init; }

    public string? Obs { get; init; }
    public bool Estado { get; init; }

    /// <summary>Quien registro el movimiento. Se guardaba en la base pero no se
    /// devolvia, asi que desde la aplicacion no habia forma de saber quien cobro.</summary>
    public string? Usuario { get; init; }
    public DateTime FechaCreacion { get; init; }
}
