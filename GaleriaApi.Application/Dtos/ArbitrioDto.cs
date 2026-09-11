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
    public int      TiendaId         { get; init; }
    public string   Codigo           { get; init; } = string.Empty;
    public string   Piso             { get; init; } = string.Empty;
    public decimal  Metraje          { get; init; }
    public int?     Reg              { get; init; }
    public bool     TieneContrato    { get; init; }
    public string   Cliente          { get; init; } = string.Empty;

    /// <summary>Metraje × factor vigente.</summary>
    public decimal  MontoCalculado   { get; init; }

    public bool     YaGenerada       { get; init; }
    public decimal  MontoGenerado    { get; init; }
    public string   ReciboGenerado   { get; init; } = string.Empty;
    public decimal  PagadoMes        { get; init; }
    public bool     CobradaMes       { get; init; }
    public decimal? MontoMesAnterior { get; init; }

    /// <summary>Se la desmarcó en el último guardado del período: arranca desmarcada.</summary>
    public bool     ExcluidaEnPeriodo   { get; init; }

    /// <summary>Se la desmarcó en el último guardado del mes anterior.</summary>
    public bool     ExcluidaMesAnterior { get; init; }
}

public sealed class ArbitrioCalculoDto
{
    public int                     Mes              { get; init; }
    public int                     Anno             { get; init; }

    /// <summary>Null si todavía no se configuró ningún factor.</summary>
    public ArbitrioFactorDto?      Factor           { get; init; }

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

    public DateTime FechaEmision     { get; init; }
    public DateTime FechaVencimiento { get; init; }

    /// <summary>Importes escritos a mano. Las tiendas que no figuran usan el calculado.</summary>
    public List<AjusteArbitrioDto> Ajustes { get; init; } = [];

    /// <summary>Tiendas con contrato que no se cobran este período (desmarcadas).</summary>
    public List<int> Excluidas { get; init; } = [];

    /// <summary>
    /// El período escrito por quien guarda («SETIEMBRE 2026»). Se exige también aquí, no solo
    /// en la pantalla: guardar crea la deuda de todo un período y no se deshace con un clic.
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
    public decimal  TotalGenerado    { get; init; }
    public decimal  TotalSinContrato { get; init; }
    public int      Generadas        { get; init; }
    public int      YaGeneradas      { get; init; }
    public int      SinContrato      { get; init; }
    public int      SinMonto         { get; init; }
    public int      Excluidas        { get; init; }
    public string   Usuario          { get; init; } = string.Empty;
    public DateTime FechaRegistro    { get; init; }

    /// <summary>Solo al generar: resumen de lo que pasó, para mostrarlo tal cual.</summary>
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

    /// <summary>GENERADA, YA_GENERADA, SIN_CONTRATO, SIN_MONTO o EXCLUIDA.</summary>
    public string   Resultado      { get; init; } = string.Empty;

    public string?  Recibo         { get; init; }
}

public sealed class ArbitrioGeneracionConDetalleDto
{
    public ArbitrioGeneracionDto              Cabecera { get; init; } = new();
    public List<ArbitrioGeneracionDetalleDto> Detalle  { get; init; } = [];
}
