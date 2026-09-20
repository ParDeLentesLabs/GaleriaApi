namespace GaleriaApi.Domain.Entities;

/// <summary>Un memorándum emitido: número, fecha, a quiénes y el contenido exacto que se imprimió.</summary>
public sealed class MemorandumEmision
{
    public int MemorandumEmisionId { get; set; }
    public int EmpresaId { get; set; }
    /// <summary>ALQUILER o MANTENIMIENTO.</summary>
    public string Tipo { get; set; } = string.Empty;
    public int Anio { get; set; }
    public string Numero { get; set; } = string.Empty;
    public DateTime Fecha { get; set; }
    public string? Periodo { get; set; }
    public string? Criterio { get; set; }
    public string? Nota { get; set; }
    public int Cartas { get; set; }
    public decimal TotalSoles { get; set; }
    public decimal TotalDolares { get; set; }
    /// <summary>JSON con las cartas tal como se imprimieron.</summary>
    public string Contenido { get; set; } = string.Empty;
    public string? Usuario { get; set; }
    /// <summary>UTC.</summary>
    public DateTime FechaRegistro { get; set; }
    public IReadOnlyList<MemorandumCartaEmitida> Destinatarios { get; set; } = [];
}

/// <summary>Una carta de la emisión: a quién y cuánto se le reclamó.</summary>
public sealed class MemorandumCartaEmitida
{
    public string Clave { get; set; } = string.Empty;
    public string? Nombre { get; set; }
    public string? Tiendas { get; set; }
    public string? Regs { get; set; }
    public decimal TotalSoles { get; set; }
    public decimal TotalDolares { get; set; }
}

/// <summary>
/// El último memorándum que recibió un inquilino, para no repetirle el mismo reclamo: si desde
/// entonces no cambió lo vencido, lo que corresponde es reimprimir aquél, no emitir otro.
/// </summary>
public sealed class MemorandumPrevio
{
    public int MemorandumEmisionId { get; init; }
    public string Numero { get; init; } = string.Empty;
    public DateTime Fecha { get; init; }
    public decimal TotalSoles { get; init; }
    public decimal TotalDolares { get; init; }
}
