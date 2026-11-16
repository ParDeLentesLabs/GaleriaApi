namespace GaleriaApi.Domain.Entities;

public sealed class GenerarGastoMantenimientoLinea
{
    public string Puesto  { get; set; } = string.Empty;
    public int    Reg     { get; set; }
    public string Piso    { get; set; } = string.Empty;
    public decimal Monto  { get; set; }
}

/// <summary>Que paso con una linea concreta al generar la deuda.</summary>
public sealed class GenerarGastoMantenimientoLineaResultado
{
    public string  Puesto { get; set; } = string.Empty;
    public decimal Monto  { get; set; }

    /// <summary>GENERADA cuando se inserto; DUPLICADA cuando ya existia el cargo del mes.</summary>
    public string  Estado { get; set; } = string.Empty;

    public string  Recibo { get; set; } = string.Empty;
}

/// <summary>
/// Resultado de generar la deuda. Se devuelve el detalle porque las lineas duplicadas
/// se omiten en silencio: sin esto la pantalla decia "generadas" tambien de las que no.
/// </summary>
public sealed class GenerarGastoMantenimientoResultado
{
    public int Insertadas { get; set; }
    public int Omitidas   { get; set; }
    public List<GenerarGastoMantenimientoLineaResultado> Detalle { get; set; } = [];
}

public sealed class GenerarGastoMantenimientoRequest
{
    public string    CConcepto  { get; set; } = string.Empty;
    public string    Concepto   { get; set; } = string.Empty;
    public string    Mes        { get; set; } = string.Empty;   // número como string, ej: "5"
    public int       Anno       { get; set; }
    public DateTime  FechaEmision    { get; set; }
    public DateTime  FechaVencimiento { get; set; }

    /// <summary>Fecha de la lectura del medidor. Deudas Varias no tiene lectura: va vacía.</summary>
    public DateTime? LecturaHasta    { get; set; }

    /// <summary>Observación del cargo (Deudas Varias, como FoxPro e_agua).</summary>
    public string?   Obs             { get; set; }

    /// <summary>Primer número de recibo. En 0 lo numera el servidor dentro de la transacción.</summary>
    public int       NumeroInicial   { get; set; }

    /// <summary>
    /// Otros códigos que cuentan como el mismo concepto al buscar si la tienda ya tiene el cargo del
    /// mes. Energía: E004 y LUZ, el código con que la generaba antes la web.
    /// </summary>
    public IReadOnlyList<string> ConceptosEquivalentes { get; set; } = [];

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
