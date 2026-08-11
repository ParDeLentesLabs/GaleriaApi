namespace GaleriaApi.Domain.Entities;

public sealed class GenerarGastoMantenimientoLinea
{
    public string Puesto  { get; set; } = string.Empty;
    public int    Reg     { get; set; }
    public string Piso    { get; set; } = string.Empty;
    public decimal Monto  { get; set; }
}

public sealed class GenerarGastoMantenimientoRequest
{
    public string    CConcepto  { get; set; } = string.Empty;
    public string    Concepto   { get; set; } = string.Empty;
    public string    Mes        { get; set; } = string.Empty;   // número como string, ej: "5"
    public int       Anno       { get; set; }
    public DateTime  FechaEmision    { get; set; }
    public DateTime  FechaVencimiento { get; set; }
    public DateTime  LecturaHasta    { get; set; }
    public int       NumeroInicial   { get; set; }
    public IReadOnlyList<GenerarGastoMantenimientoLinea> Lineas { get; set; } = [];
}

public sealed class PadronLuzItem
{
    public string  Puesto          { get; set; } = string.Empty;
    public string  PisoNombre      { get; set; } = string.Empty;
    public string  Nombre          { get; set; } = string.Empty;
    public int     Reg             { get; set; }
    public string  Situacion       { get; set; } = string.Empty;
    public decimal LecturaAnterior { get; set; }
    public decimal LecturaActual   { get; set; }
    public decimal Consumo         { get; set; }
    public decimal Luz             { get; set; }
    public string  MarcaLuz        { get; set; } = string.Empty;
}

public sealed class PadronAguaItem
{
    public string  Puesto                { get; set; } = string.Empty;
    public string  PisoNombre            { get; set; } = string.Empty;
    public string  Nombre                { get; set; } = string.Empty;
    public int     Reg                   { get; set; }
    public string  Situacion             { get; set; } = string.Empty;
    public decimal LecturaAguaAnterior   { get; set; }
    public decimal LecturaAguaActual     { get; set; }
    public decimal ConsumoAgua           { get; set; }
    public decimal Agua                  { get; set; }
    public string  MarcaAgua             { get; set; } = string.Empty;
}
