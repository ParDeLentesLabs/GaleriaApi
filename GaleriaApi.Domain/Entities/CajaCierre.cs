namespace GaleriaApi.Domain.Entities;

/// <summary>El cierre de la caja de un día: quién la cerró (o si fue automático a medianoche) y sus totales a esa hora.</summary>
public sealed class CajaCierre
{
    public int EmpresaId { get; init; }
    public DateTime Fecha { get; init; }
    public bool Automatico { get; init; }
    public int? UsuarioId { get; init; }
    public string? Usuario { get; init; }
    public decimal IngresoSoles { get; init; }
    public decimal SalidaSoles { get; init; }
    public decimal IngresoDolares { get; init; }
    public decimal SalidaDolares { get; init; }
    public int Recibos { get; init; }

    /// <summary>Hora de Lima en que se cerró.</summary>
    public DateTime FechaRegistro { get; init; }
}

/// <summary>Un cambio hecho en un día con la caja ya cerrada (la administración, con motivo).</summary>
public sealed class CajaReapertura
{
    public int CajaReaperturaId { get; init; }
    public int EmpresaId { get; init; }
    public DateTime Fecha { get; init; }

    /// <summary>COBRO, ANULACION, EGRESO o ANULACION_EGRESO.</summary>
    public string Accion { get; init; } = string.Empty;
    public string? Recibo { get; init; }
    public string Motivo { get; init; } = string.Empty;
    public int? UsuarioId { get; init; }
    public string? Usuario { get; init; }

    /// <summary>Hora de Lima.</summary>
    public DateTime FechaRegistro { get; init; }
}
