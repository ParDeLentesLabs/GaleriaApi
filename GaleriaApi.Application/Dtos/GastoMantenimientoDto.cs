namespace GaleriaApi.Application.Dtos;

public sealed class PadronLuzItemDto
{
    public string  Puesto           { get; set; } = string.Empty;
    public string  PisoNombre       { get; set; } = string.Empty;
    public string  Nombre           { get; set; } = string.Empty;
    public int     Reg              { get; set; }
    public string  Situacion        { get; set; } = string.Empty;
    public decimal LecturaAnterior  { get; set; }
    public decimal LecturaActual    { get; set; }
    public decimal Consumo          { get; set; }
    public decimal Luz              { get; set; }
    public string  MarcaLuz         { get; set; } = string.Empty;
}

public sealed class PadronAguaItemDto
{
    public string  Puesto               { get; set; } = string.Empty;
    public string  PisoNombre           { get; set; } = string.Empty;
    public string  Nombre               { get; set; } = string.Empty;
    public int     Reg                  { get; set; }
    public string  Situacion            { get; set; } = string.Empty;
    public decimal LecturaAguaAnterior  { get; set; }
    public decimal LecturaAguaActual    { get; set; }
    public decimal ConsumoAgua          { get; set; }
    public decimal Agua                 { get; set; }
    public string  MarcaAgua            { get; set; } = string.Empty;
}

/// <summary>Un factor del agua (S/ por m³): el último guardado o uno del histórico.</summary>
public sealed class FactorServicioDto
{
    public decimal   Factor        { get; set; }
    public string?   Usuario       { get; set; }

    /// <summary>Hora de Lima en que se guardó. Null cuando se dedujo de las lecturas.</summary>
    public DateTime? FechaRegistro { get; set; }

    /// <summary>HISTORIAL: guardado con unas lecturas. LECTURAS: deducido de las ya guardadas (aún sin histórico).</summary>
    public string    Origen        { get; set; } = string.Empty;
}

/// <summary>Con qué factor abre la pantalla de agua y los últimos cambios.</summary>
public sealed class FactorAguaDto
{
    /// <summary>El último guardado; sin histórico, el deducido de las lecturas; null si no hay de dónde sacarlo.</summary>
    public FactorServicioDto? Actual { get; set; }

    /// <summary>Del más reciente al más antiguo.</summary>
    public List<FactorServicioDto> Historial { get; set; } = [];
}

public sealed class ActualizarLecturaLineaDto
{
    public string  Puesto          { get; set; } = string.Empty;
    public decimal LecturaActual   { get; set; }
}

public sealed class ActualizarLecturasDto
{
    public decimal Factor  { get; set; } = 1m;
    public int     Anno    { get; set; } = DateTime.Today.Year;
    public int     Mes     { get; set; } = DateTime.Today.Month;
    public List<ActualizarLecturaLineaDto> Lineas { get; set; } = [];
}


public sealed class GastoMantenimientoItemDto
{
    public string  Puesto     { get; set; } = string.Empty;
    public string  PisoNombre { get; set; } = string.Empty;

    /// <summary>Cliente que ocupa la tienda; si no hay inquilino, el nombre del padron.</summary>
    public string  Nombre     { get; set; } = string.Empty;

    /// <summary>Nombre propio del padron, normalmente el del local ("LOCAL 101").</summary>
    public string  Local      { get; set; } = string.Empty;

    public bool    TieneCliente { get; set; }

    /// <summary>No hay a quien cobrarle: el nombre mostrado es la etiqueta del local.</summary>
    public bool    SinCliente { get; set; }

    public decimal Metraje    { get; set; }
    public decimal Varios     { get; set; }
    public string  Situacion  { get; set; } = string.Empty;
    public int     Reg        { get; set; }
    public bool    TieneLibre { get; set; }

    // Estado del cargo del mes consultado (vacio si no se pidio mes/anno/concepto).
    public decimal MontoMes   { get; set; }
    public bool    YaGenerada { get; set; }
    public string  ReciboMes  { get; set; } = string.Empty;
    public decimal PagadoMes  { get; set; }
    public bool    CobradaMes { get; set; }
}

public sealed class GenerarGastoLineaResultadoDto
{
    public string  Puesto { get; set; } = string.Empty;
    public decimal Monto  { get; set; }

    /// <summary>GENERADA o DUPLICADA.</summary>
    public string  Estado { get; set; } = string.Empty;

    public string  Recibo { get; set; } = string.Empty;
}

public sealed class GenerarGastoResultadoDto
{
    public int Insertadas { get; set; }
    public int Omitidas   { get; set; }
    public string Message { get; set; } = string.Empty;
    public List<GenerarGastoLineaResultadoDto> Detalle { get; set; } = [];
}

public sealed class ConceptoMantenimientoDto
{
    public string CConcepto { get; set; } = string.Empty;
    public string Concepto  { get; set; } = string.Empty;
}

public sealed class GenerarGastoLineaDto
{
    public string  Puesto { get; set; } = string.Empty;
    public int     Reg    { get; set; }
    public string  Piso   { get; set; } = string.Empty;
    public decimal Monto  { get; set; }
}

public sealed class GenerarGastoMantenimientoDto
{
    public string  CConcepto         { get; set; } = string.Empty;
    public string  Concepto          { get; set; } = string.Empty;
    public int     Mes               { get; set; }
    public int     Anno              { get; set; }
    public DateTime FechaEmision     { get; set; }
    public DateTime FechaVencimiento { get; set; }
    public DateTime LecturaHasta     { get; set; }
    public int     NumeroInicial     { get; set; }
    public List<GenerarGastoLineaDto> Lineas { get; set; } = [];
}
