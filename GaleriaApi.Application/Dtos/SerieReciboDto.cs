namespace GaleriaApi.Application.Dtos;

public sealed class SerieReciboDto
{
    public int SerieId { get; init; }
    public string Codigo { get; init; } = string.Empty;
    public string Descripcion { get; init; } = string.Empty;
    public string Prefijo { get; init; } = string.Empty;
    public int NumeroActual { get; init; }
    public bool Activa { get; init; }
    public DateTime FechaCreacion { get; init; }

    /// <summary>
    /// Número que le tocará al próximo recibo de esa serie, calculado de los recibos ya
    /// emitidos: es el que usa la cobranza (MAX + 1), no el contador de esta tabla.
    /// </summary>
    public int ProximoNumero { get; init; }
}

public sealed class CrearSerieReciboDto
{
    public string Codigo { get; init; } = string.Empty;
    public string Descripcion { get; init; } = string.Empty;
    public string Prefijo { get; init; } = string.Empty;
    public int NumeroActual { get; init; }
}

public sealed class ActualizarSerieReciboDto
{
    public string Descripcion { get; init; } = string.Empty;
    public string Prefijo { get; init; } = string.Empty;
    public int NumeroActual { get; init; }
    public bool Activa { get; init; }
}
