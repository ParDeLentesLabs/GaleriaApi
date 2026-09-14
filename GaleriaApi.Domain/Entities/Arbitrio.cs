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

/// <summary>Una tienda del catálogo con su contrato (si lo tiene) y lo guardado en el período.</summary>
public sealed class ArbitrioTienda
{
    public int      TiendaId      { get; set; }
    public string   Codigo        { get; set; } = string.Empty;
    public string   Piso          { get; set; } = string.Empty;
    public decimal  Metraje       { get; set; }

    /// <summary>El registro del contrato activo; sin contrato, el de la tienda en el catálogo.</summary>
    public int?     Reg           { get; set; }

    public bool     TieneContrato { get; set; }

    /// <summary>
    /// Marcada como libre en el catálogo. El sistema anterior no le registraba arbitrio, así que la
    /// pantalla la propone desmarcada; se calcula igual y se puede marcar.
    /// </summary>
    public bool     Libre         { get; set; }

    public string   Cliente       { get; set; } = string.Empty;

    /// <summary>Resultado de la tienda en el último guardado del período; null si no figura en ninguno.</summary>
    public string?  GuardadoResultado   { get; set; }

    /// <summary>Importe con que quedó en el último guardado del período.</summary>
    public decimal? GuardadoMonto       { get; set; }

    /// <summary>Importe con que quedó en el último guardado del mes anterior, para poder copiarlo.</summary>
    public decimal? MontoMesAnterior    { get; set; }

    /// <summary>En el último guardado del mes anterior estaba desmarcada.</summary>
    public bool     ExcluidaMesAnterior { get; set; }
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

    /// <summary>Tiendas desmarcadas: quedan en la foto con su importe, pero sin arbitrio registrado.</summary>
    public IReadOnlySet<int> Excluidas { get; set; } = new HashSet<int>();

    /// <summary>Guardar los importes en soles enteros, como el sistema anterior.</summary>
    public bool Redondear { get; set; }
}

/// <summary>
/// Cabecera de un guardado: una fila por cada vez que se guardan los arbitrios de un período. El
/// último guardado del período es el vigente; los anteriores quedan como historial.
/// </summary>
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

    /// <summary>Lo que la administración paga por las tiendas registradas.</summary>
    public decimal  TotalGenerado        { get; set; }

    /// <summary>De lo registrado, lo de tiendas sin contrato.</summary>
    public decimal  TotalSinContrato     { get; set; }

    /// <summary>Tiendas con arbitrio registrado.</summary>
    public int      Generadas            { get; set; }

    /// <summary>Solo en guardados de cuando el arbitrio se cargaba al inquilino; hoy siempre 0.</summary>
    public int      YaGeneradas          { get; set; }

    public int      SinContrato          { get; set; }
    public int      SinMonto             { get; set; }
    public int      Excluidas            { get; set; }
    public string   Usuario              { get; set; } = string.Empty;
    public DateTime FechaRegistro        { get; set; }

    /// <summary>Los importes se guardaron en soles enteros.</summary>
    public bool     Redondeo             { get; set; }
}

/// <summary>
/// Foto de una tienda en un guardado. Va desnormalizada a propósito: el histórico tiene que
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

    /// <summary>Solo en guardados de cuando el arbitrio se cargaba al inquilino.</summary>
    public string?  Recibo         { get; set; }

    /// <summary>Solo en guardados de cuando el arbitrio se cargaba al inquilino.</summary>
    public int?     MovimientoId   { get; set; }
}

public sealed class ArbitrioGeneracionResultado
{
    public ArbitrioGeneracion              Cabecera { get; set; } = new();
    public List<ArbitrioGeneracionDetalle> Detalle  { get; set; } = [];

    /// <summary>El período ya tenía un guardado, que queda en el historial.</summary>
    public bool ReemplazaAnterior { get; set; }
}
