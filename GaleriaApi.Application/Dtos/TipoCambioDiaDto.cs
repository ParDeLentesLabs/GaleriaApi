namespace GaleriaApi.Application.Dtos;

/// <summary>El tipo de cambio que escribió la oficina y con el que se convierten los cobros.</summary>
public sealed class TipoCambioDiaDto
{
    public int TipoCambioDiaId { get; init; }
    public DateTime Fecha { get; init; }
    public decimal Valor { get; init; }

    /// <summary>False cuando es una corrección anterior que quedó en el histórico.</summary>
    public bool Vigente { get; init; }

    public string? Usuario { get; init; }
    public string? Observacion { get; init; }
    public DateTime FechaRegistro { get; init; }
}

/// <summary>Lo que manda la pantalla de Mantenimiento → Tipo de Cambio al guardar.</summary>
public sealed class GuardarTipoCambioDiaDto
{
    /// <summary>Vacía = hoy.</summary>
    public DateTime? Fecha { get; init; }

    /// <summary>Soles por dólar, como lo escribe la oficina (p. ej. 3.7850).</summary>
    public decimal Valor { get; init; }

    public string? Observacion { get; init; }
}
