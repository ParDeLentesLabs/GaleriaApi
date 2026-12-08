using System.ComponentModel.DataAnnotations;

namespace GaleriaApi.Application.Dtos;

public sealed class EnergiaConfiguracionDto
{
    /// <summary>Soles por kW.</summary>
    public decimal Factor    { get; init; }

    /// <summary>Consumo redondeado hacia arriba a soles enteros, como el sistema anterior.</summary>
    public bool    Redondear { get; init; }
}

public sealed class EnergiaFilaDto
{
    public int      PadronId        { get; init; }
    public string   Puesto          { get; init; } = string.Empty;
    public string   Piso            { get; init; } = string.Empty;
    public string   Socio           { get; init; } = string.Empty;
    public int      Reg             { get; init; }
    public string   Situacion       { get; init; } = string.Empty;
    public bool     Libre           { get; init; }
    public decimal  LecturaAnterior { get; init; }
    public decimal  LecturaActual   { get; init; }
    public decimal? LecturaManual   { get; init; }

    /// <summary>kW: L. Actual − L. Anterior.</summary>
    public decimal  Diferencia      { get; init; }

    /// <summary>Soles: diferencia × factor, con el redondeo vigente.</summary>
    public decimal  Consumo         { get; init; }

    /// <summary>Recibo de la deuda de energía del período; null si todavía no se generó.</summary>
    public string?  ReciboMes       { get; init; }
    public decimal? MontoMes        { get; init; }
    public decimal  PagadoMes       { get; init; }
    public bool     CobradaMes      { get; init; }

    /// <summary>Contrato ACTUAL que terminó antes del mes: la pantalla avisa que falta renovarlo o cerrarlo.</summary>
    public bool     VencidoSinRenovar { get; init; }
}

public sealed class EnergiaCalculoDto
{
    public int                  Mes       { get; init; }
    public int                  Anno      { get; init; }
    public string               Periodo   { get; init; } = string.Empty;
    public decimal              Factor    { get; init; }
    public bool                 Redondear { get; init; }
    public List<EnergiaFilaDto> Filas     { get; init; } = [];
}

public sealed class GuardarLecturaEnergiaDto
{
    /// <summary>anterior, actual o manual.</summary>
    [Required, MaxLength(10)]
    public string   Campo { get; init; } = string.Empty;

    /// <summary>En blanco (o 0) solo la lectura manual: la deja pendiente de tomar.</summary>
    public decimal? Valor { get; init; }
}

public sealed class LecturaManualLineaDto
{
    [Range(1, int.MaxValue)]
    public int      PadronId { get; init; }

    public decimal? Valor    { get; init; }
}

public sealed class GuardarLecturasManualesDto
{
    public List<LecturaManualLineaDto> Lineas { get; init; } = [];
}

public sealed class ConvertirLecturasDto
{
    [Range(1, 12)]
    public int Mes  { get; init; }

    [Range(2000, 2100)]
    public int Anno { get; init; }
}

public sealed class EnergiaConversionDto
{
    public int    Convertidas          { get; init; }
    public int    YaConvertidas        { get; init; }
    public int    FaltaConvertirActual { get; init; }
    public int    SinLecturaManual     { get; init; }
    public string Message              { get; init; } = string.Empty;
}

public sealed class GenerarDeudaEnergiaDto
{
    [Range(1, 12)]
    public int      Mes              { get; init; }

    [Range(2000, 2100)]
    public int      Anno             { get; init; }

    /// <summary>El factor y el redondeo con que se genera quedan como los vigentes.</summary>
    public decimal  Factor           { get; init; }
    public bool     Redondear        { get; init; }

    public DateTime FechaEmision     { get; init; }
    public DateTime FechaVencimiento { get; init; }

    /// <summary>Hasta qué fecha es la lectura (CtaCte.Hasta).</summary>
    public DateTime LecturaHasta     { get; init; }

    /// <summary>Tiendas desmarcadas (PadronId): no generan deuda.</summary>
    public List<int> Excluidas       { get; init; } = [];

    /// <summary>El período escrito por quien genera («SETIEMBRE 2026»).</summary>
    [MaxLength(40)]
    public string?  Confirmacion     { get; init; }
}

public sealed class EnergiaGeneracionDto
{
    public int     Insertadas { get; init; }
    public int     Omitidas   { get; init; }
    public decimal Total      { get; init; }
    public string  Message    { get; init; } = string.Empty;
    public List<GenerarGastoLineaResultadoDto> Detalle { get; init; } = [];
}
