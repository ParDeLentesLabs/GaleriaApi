namespace GaleriaApi.Application.Dtos;

/// <summary>Estado de la caja de un día.</summary>
public sealed class CajaDiaDto
{
    public DateTime Fecha { get; init; }
    public bool Cerrada { get; init; }

    /// <summary>ABIERTA, CERRADA (a mano), AUTOMATICA (a medianoche) o PASADA (día anterior sin registro de cierre).</summary>
    public string Estado { get; init; } = "ABIERTA";
    public string? CerradaPor { get; init; }
    public DateTime? CerradaEn { get; init; }
    public decimal IngresoSoles { get; init; }
    public decimal SalidaSoles { get; init; }
    public decimal IngresoDolares { get; init; }
    public decimal SalidaDolares { get; init; }
    public int Recibos { get; init; }

    /// <summary>Cambios hechos en el día después del cierre.</summary>
    public IReadOnlyList<CajaReaperturaDto> Reaperturas { get; init; } = [];
}

public sealed class CajaReaperturaDto
{
    public DateTime Fecha { get; init; }
    public string Accion { get; init; } = string.Empty;
    public string? Recibo { get; init; }
    public string Motivo { get; init; } = string.Empty;
    public string? Usuario { get; init; }
    public DateTime FechaRegistro { get; init; }
}

/// <summary>Lista de días con su cierre y las reaperturas del rango.</summary>
public sealed class CajaCierresDto
{
    public DateTime Hoy { get; init; }
    public CajaDiaDto CajaDeHoy { get; init; } = null!;
    public IReadOnlyList<CajaDiaDto> Dias { get; init; } = [];
    public IReadOnlyList<CajaReaperturaDto> Reaperturas { get; init; } = [];
}
