using System.ComponentModel.DataAnnotations;

namespace GaleriaApi.Application.Dtos;

public sealed class ArbitrioFactorDto
{
    public int      Id           { get; init; }

    /// <summary>Soles por m².</summary>
    public decimal  Valor        { get; init; }

    public DateTime VigenteDesde { get; init; }
    public string   Usuario      { get; init; } = string.Empty;
    public string?  Observacion  { get; init; }
}

public sealed class CambiarFactorArbitrioDto
{
    /// <summary>Soles por m². Se valida en el dominio (mayor a cero, hasta 4 decimales).</summary>
    public decimal Valor { get; init; }

    [MaxLength(250)]
    public string? Observacion { get; init; }
}

public sealed class ArbitrioTiendaDto
{
    public int      TiendaId      { get; init; }
    public string   Codigo        { get; init; } = string.Empty;
    public string   Piso          { get; init; } = string.Empty;
    public decimal  Metraje       { get; init; }
    public int?     Reg           { get; init; }
    public bool     TieneContrato { get; init; }

    /// <summary>Libre en el catálogo: la pantalla la propone desmarcada, como el sistema anterior.</summary>
    public bool     Libre         { get; init; }

    public string   Cliente       { get; init; } = string.Empty;

    /// <summary>Metraje × factor vigente, a céntimos.</summary>
    public decimal  MontoCalculado { get; init; }

    /// <summary>El mismo cálculo en soles enteros, para cuando se elige «Redondear».</summary>
    public decimal  MontoRedondeado { get; init; }

    /// <summary>Resultado en el último guardado del período (GENERADA, EXCLUIDA, SIN_MONTO…); null si no figura.</summary>
    public string?  GuardadoResultado { get; init; }

    /// <summary>Importe con que quedó en el último guardado del período.</summary>
    public decimal? GuardadoMonto     { get; init; }

    public decimal? MontoMesAnterior    { get; init; }
    public bool     ExcluidaMesAnterior { get; init; }
}

public sealed class ArbitrioCalculoDto
{
    public int                     Mes              { get; init; }
    public int                     Anno             { get; init; }

    /// <summary>Null si todavía no se configuró ningún factor.</summary>
    public ArbitrioFactorDto?      Factor           { get; init; }

    /// <summary>El guardado vigente del período; null si todavía no se guardó.</summary>
    public ArbitrioGeneracionDto?  UltimoGuardado   { get; init; }

    /// <summary>
    /// Cómo arranca «Redondear»: como el guardado vigente del período o, si no hay, como el último
    /// guardado de la galería.
    /// </summary>
    public bool                    RedondeoSugerido { get; init; }

    public int                     TotalTiendas     { get; init; }
    public int                     ConContrato      { get; init; }
    public int                     SinContrato      { get; init; }
    public decimal                 TotalMetros      { get; init; }
    public decimal                 TotalCalculado   { get; init; }
    public decimal                 TotalConContrato { get; init; }
    public decimal                 TotalSinContrato { get; init; }
    public List<ArbitrioTiendaDto> Tiendas          { get; init; } = [];
}

public sealed class AjusteArbitrioDto
{
    [Range(1, int.MaxValue)]
    public int     TiendaId { get; init; }

    public decimal Monto    { get; init; }
}

public sealed class GenerarArbitriosPeriodoDto
{
    [Range(1, 12)]
    public int Mes { get; init; }

    [Range(2000, 2100)]
    public int Anno { get; init; }

    /// <summary>Opcionales: el arbitrio no emite recibos. Sin ellas se usa el mes del período.</summary>
    public DateTime FechaEmision     { get; init; }
    public DateTime FechaVencimiento { get; init; }

    /// <summary>Importes escritos a mano. Las tiendas que no figuran usan el calculado.</summary>
    public List<AjusteArbitrioDto> Ajustes { get; init; } = [];

    /// <summary>Tiendas desmarcadas: la administración no registra arbitrio por ellas este período.</summary>
    public List<int> Excluidas { get; init; } = [];

    /// <summary>Guardar todos los importes en soles enteros, como el sistema anterior.</summary>
    public bool Redondear { get; init; }

    /// <summary>
    /// El período escrito por quien guarda («SETIEMBRE 2026»). Se exige también aquí, no solo en la
    /// pantalla: guardar reemplaza los arbitrios de todo el período.
    /// </summary>
    [MaxLength(40)]
    public string? Confirmacion { get; init; }
}

public sealed class ArbitrioGeneracionDto
{
    public int      Id               { get; init; }
    public int      Mes              { get; init; }
    public int      Anno             { get; init; }
    public string   Periodo          { get; init; } = string.Empty;
    public decimal  Factor           { get; init; }
    public DateTime FechaEmision     { get; init; }
    public DateTime FechaVencimiento { get; init; }
    public int      TotalTiendas     { get; init; }
    public decimal  TotalMetros      { get; init; }
    public decimal  TotalCalculado   { get; init; }

    /// <summary>Lo que la administración paga por las tiendas registradas.</summary>
    public decimal  TotalGenerado    { get; init; }

    /// <summary>De lo registrado, lo de tiendas sin contrato (SinContrato dice cuántas).</summary>
    public decimal  TotalSinContrato { get; init; }

    /// <summary>Tiendas con arbitrio registrado.</summary>
    public int      Generadas        { get; init; }

    public int      YaGeneradas      { get; init; }
    public int      SinContrato      { get; init; }
    public int      SinMonto         { get; init; }
    public int      Excluidas        { get; init; }
    public string   Usuario          { get; init; } = string.Empty;
    public DateTime FechaRegistro    { get; init; }

    /// <summary>Los importes se guardaron en soles enteros.</summary>
    public bool     Redondeo         { get; init; }

    /// <summary>Solo al guardar: resumen de lo que pasó, para mostrarlo tal cual.</summary>
    public string?  Message          { get; init; }
}

public sealed class ArbitrioGeneracionDetalleDto
{
    public int      TiendaId       { get; init; }
    public string   Codigo         { get; init; } = string.Empty;
    public string   Piso           { get; init; } = string.Empty;
    public int?     Reg            { get; init; }
    public string   Cliente        { get; init; } = string.Empty;
    public decimal  Metraje        { get; init; }
    public decimal  Factor         { get; init; }
    public decimal  MontoCalculado { get; init; }
    public decimal  MontoFinal     { get; init; }

    /// <summary>GENERADA, EXCLUIDA o SIN_MONTO; YA_GENERADA y SIN_CONTRATO en guardados antiguos.</summary>
    public string   Resultado      { get; init; } = string.Empty;

    /// <summary>Solo en guardados de cuando el arbitrio se cargaba al inquilino.</summary>
    public string?  Recibo         { get; init; }
}

public sealed class ArbitrioGeneracionConDetalleDto
{
    public ArbitrioGeneracionDto              Cabecera { get; init; } = new();
    public List<ArbitrioGeneracionDetalleDto> Detalle  { get; init; } = [];
}
