namespace GaleriaApi.Domain.Entities;

/// <summary>Los contratos de un cliente y de su tienda, con su situación y sus renovaciones.</summary>
public sealed class HistorialContratos
{
    public int PadronId { get; init; }
    public string Tienda { get; init; } = string.Empty;
    public string Nombre { get; init; } = string.Empty;
    public string? Dni { get; init; }
    public string? Ruc { get; init; }
    public IReadOnlyList<ContratoHistorial> Contratos { get; init; } = [];
    public IReadOnlyList<MemorandumRecibido> Memorandums { get; init; } = [];
}

/// <summary>Un contrato del historial.</summary>
public sealed class ContratoHistorial
{
    public SituacionActual Situacion { get; init; } = new();
    public bool MismoCliente { get; init; }
    public bool MismaTienda { get; init; }
    public int? RenovadoDesdePadronId { get; init; }
    public int? RenovadoDesdeReg { get; init; }
    public int? RenovadoEnPadronId { get; init; }
    public int? RenovadoEnReg { get; init; }
    /// <summary>Cuándo se creó este contrato como renovación de otro (hora de Lima).</summary>
    public DateTime? FechaRenovacion { get; init; }
    public string? UsuarioRenovacion { get; init; }
}

/// <summary>Un memorándum que se le envió al cliente.</summary>
public sealed class MemorandumRecibido
{
    public int MemorandumEmisionId { get; init; }
    public string Tipo { get; init; } = string.Empty;
    public string Numero { get; init; } = string.Empty;
    public DateTime Fecha { get; init; }
    public string? Periodo { get; init; }
    public string? Tiendas { get; init; }
    public decimal TotalSoles { get; init; }
    public decimal TotalDolares { get; init; }
}
