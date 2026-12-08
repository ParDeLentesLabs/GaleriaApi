namespace GaleriaApi.Domain.Entities;

/// <summary>Factor (soles por kW) y redondeo con que se calcula el consumo de energía.</summary>
public sealed class EnergiaConfiguracion
{
    public decimal Factor { get; init; }
    public bool Redondear { get; init; }

    /// <summary>Null si todavía no se guardó y se usan los valores por defecto.</summary>
    public DateTime? FechaModificacion { get; init; }
}

/// <summary>Una tienda del padrón con sus lecturas y la deuda de energía del período consultado.</summary>
public sealed class EnergiaFila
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

    /// <summary>Recibo de la deuda de energía del período; null si todavía no se generó.</summary>
    public string?  ReciboMes       { get; init; }
    public decimal? MontoMes        { get; init; }
    public decimal  PagadoMes       { get; init; }
    public bool     CobradaMes      { get; init; }

    /// <summary>Contrato ACTUAL que terminó antes del mes consultado: nadie lo renovó ni lo cerró.</summary>
    public bool     VencidoSinRenovar { get; init; }
}

/// <summary>Lo que hizo un paso de conversión de lecturas.</summary>
public sealed class EnergiaConversionResultado
{
    public int Convertidas { get; init; }

    /// <summary>Paso 2: tiendas con la L. Actual ya en cero, que no se tocan.</summary>
    public int YaConvertidas { get; init; }

    /// <summary>Paso 3: tiendas con lectura manual cuya L. Actual todavía no pasó a L. Anterior.</summary>
    public int FaltaConvertirActual { get; init; }

    /// <summary>Paso 3: tiendas sin lectura manual.</summary>
    public int SinLecturaManual { get; init; }
}
