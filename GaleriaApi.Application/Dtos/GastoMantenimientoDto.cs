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
    public string  Nombre     { get; set; } = string.Empty;
    public decimal Metraje    { get; set; }
    public decimal Varios     { get; set; }
    public string  Situacion  { get; set; } = string.Empty;
    public int     Reg        { get; set; }
    public bool    TieneLibre { get; set; }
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
