using GaleriaApi.Domain.Services;

namespace GaleriaApi.Domain.Entities;

/// <summary>
/// Contrato que empieza a mitad de mes, con sus cuotas de mantenimiento desde ese mes y el
/// descuento que ya tenga registrado.
/// </summary>
public sealed record DescuentoProRataFila
{
    public int      PadronId     { get; init; }
    public string   Tienda       { get; init; } = string.Empty;
    public int      Reg          { get; init; }
    public string?  Inquilino    { get; init; }
    public string?  Piso         { get; init; }
    public DateTime FechaInicio  { get; init; }

    /// <summary>
    /// Hay un contrato anterior del mismo inquilino en la tienda que termina el día en que
    /// empieza este: la tienda no estuvo libre, así que normalmente no corresponde descuento.
    /// </summary>
    public bool EsRenovacion { get; init; }

    public IReadOnlyList<CuotaDescontable> Cuotas { get; init; } = [];

    public DescuentoRegistrado? Registrado { get; init; }
}

/// <summary>Descuento guardado para el contrato (dbo.Descuento) y las cuotas que rebajó.</summary>
public sealed record DescuentoRegistrado
{
    public int       DescuentoId     { get; init; }
    public bool      Aplicado        { get; init; }
    public decimal   Monto           { get; init; }
    public DateTime? FechaAplicacion { get; init; }
    public string?   Usuario         { get; init; }
    public IReadOnlyList<DescuentoCuotaAplicada> Cuotas { get; init; } = [];
}

public sealed record DescuentoCuotaAplicada(int CuotaId, int Mes, int Anno, decimal Descuento, bool CerroCuota);

/// <summary>Descuento pedido para un contrato.</summary>
public sealed record DescuentoSolicitud(int Reg, decimal Descuento);

/// <summary>Resultado de aplicar un descuento: la cuota rebajada y cómo quedó.</summary>
public sealed record DescuentoAplicacion(
    int DescuentoId,
    string Tienda,
    int Reg,
    decimal Descuento,
    int CuotaId,
    int Mes,
    int Anno,
    decimal MontoAntes,
    decimal MontoNuevo,
    bool CuotaSaldada);

/// <summary>Resultado de quitar un descuento.</summary>
public sealed record DescuentoQuitado(int DescuentoId, string Tienda, int Reg, decimal Restituido, int Cuotas);
