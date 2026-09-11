namespace GaleriaApi.Domain.Entities;

/// <summary>Una fila del histórico de factores. El vigente es el último registrado.</summary>
public sealed class ArbitrioFactor
{
    public int      ArbitrioFactorId { get; set; }
    public int      EmpresaId        { get; set; }

    /// <summary>Soles por m².</summary>
    public decimal  Valor            { get; set; }

    public DateTime VigenteDesde     { get; set; }
    public string   Usuario          { get; set; } = string.Empty;
    public string?  Observacion      { get; set; }
}

/// <summary>Una tienda del catálogo con su contrato (si lo tiene) y el estado del período.</summary>
public sealed class ArbitrioTienda
{
    public int      TiendaId         { get; set; }
    public string   Codigo           { get; set; } = string.Empty;
    public string   Piso             { get; set; } = string.Empty;
    public decimal  Metraje          { get; set; }

    /// <summary>Contrato activo de la tienda; null si está libre.</summary>
    public int?     Reg              { get; set; }

    public string   Cliente          { get; set; } = string.Empty;

    public bool     YaGenerada       { get; set; }
    public decimal  MontoGenerado    { get; set; }
    public string   ReciboGenerado   { get; set; } = string.Empty;
    public decimal  PagadoMes        { get; set; }
    public bool     CobradaMes       { get; set; }

    /// <summary>Importe con el que se generó el mes anterior, para poder copiarlo.</summary>
    public decimal? MontoMesAnterior { get; set; }

    /// <summary>
    /// En el último guardado de este período se la desmarcó. Sigue desmarcada en los guardados
    /// siguientes: si no, se le cobraría sin que nadie lo decida.
    /// </summary>
    public bool     ExcluidaEnPeriodo   { get; set; }

    /// <summary>En el último guardado del mes anterior se la desmarcó.</summary>
    public bool     ExcluidaMesAnterior { get; set; }

    public bool TieneContrato => Reg.HasValue;
}

public sealed class GenerarArbitriosRequest
{
    public int      Mes              { get; set; }
    public int      Anno             { get; set; }
    public DateTime FechaEmision     { get; set; }
    public DateTime FechaVencimiento { get; set; }
    public string   Usuario          { get; set; } = string.Empty;

    /// <summary>Importes escritos a mano por tienda; el resto usa el calculado con el factor.</summary>
    public IReadOnlyDictionary<int, decimal> Ajustes { get; set; } = new Dictionary<int, decimal>();

    /// <summary>Tiendas con contrato que se desmarcaron: quedan en la foto, pero no se cobran.</summary>
    public IReadOnlySet<int> Excluidas { get; set; } = new HashSet<int>();
}

/// <summary>Cabecera de una generación: una fila por cada vez que se generan arbitrios.</summary>
public sealed class ArbitrioGeneracion
{
    public int      ArbitrioGeneracionId { get; set; }
    public int      EmpresaId            { get; set; }
    public int      Mes                  { get; set; }
    public int      Anno                 { get; set; }
    public int?     ArbitrioFactorId     { get; set; }
    public decimal  Factor               { get; set; }
    public DateTime FechaEmision         { get; set; }
    public DateTime FechaVencimiento     { get; set; }
    public int      TotalTiendas         { get; set; }
    public decimal  TotalMetros          { get; set; }
    public decimal  TotalCalculado       { get; set; }
    public decimal  TotalGenerado        { get; set; }
    public decimal  TotalSinContrato     { get; set; }
    public int      Generadas            { get; set; }
    public int      YaGeneradas          { get; set; }
    public int      SinContrato          { get; set; }
    public int      SinMonto             { get; set; }
    public int      Excluidas            { get; set; }
    public string   Usuario              { get; set; } = string.Empty;
    public DateTime FechaRegistro        { get; set; }
}

/// <summary>
/// Foto de una tienda en una generación. Va desnormalizada a propósito: el histórico tiene que
/// seguir leyéndose igual aunque después cambien el metraje, el contrato o el factor, y así
/// se puede llevar tal cual a un almacén analítico sin reconstruir cruces.
/// </summary>
public sealed class ArbitrioGeneracionDetalle
{
    public int      TiendaId       { get; set; }
    public string   Codigo         { get; set; } = string.Empty;
    public string   Piso           { get; set; } = string.Empty;
    public int?     Reg            { get; set; }
    public string   Cliente        { get; set; } = string.Empty;
    public decimal  Metraje        { get; set; }
    public decimal  Factor         { get; set; }
    public decimal  MontoCalculado { get; set; }
    public decimal  MontoFinal     { get; set; }
    public string   Resultado      { get; set; } = string.Empty;
    public string?  Recibo         { get; set; }
    public int?     MovimientoId   { get; set; }
}

public sealed class ArbitrioGeneracionResultado
{
    public ArbitrioGeneracion              Cabecera { get; set; } = new();
    public List<ArbitrioGeneracionDetalle> Detalle  { get; set; } = [];
}
