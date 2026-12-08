namespace GaleriaApi.Application.Dtos;

public sealed class ConstanteImpuestoDto
{
    public int ConstanteImpuestoId { get; init; }
    public decimal PorcentajeRenta { get; init; }
    public decimal PorcentajeIGV { get; init; }
    public decimal UIT { get; init; }
    public decimal TasaRetencion { get; init; }
    public string Observacion { get; init; } = string.Empty;
    public DateTime FechaModificacion { get; init; }
}

public sealed class ActualizarConstanteImpuestoDto
{
    public decimal PorcentajeRenta { get; init; }
    public decimal PorcentajeIGV { get; init; }
    public decimal UIT { get; init; }
    public decimal TasaRetencion { get; init; }
    public string Observacion { get; init; } = string.Empty;
}

public sealed class PeriodoImpuestoDto
{
    public int PeriodoId { get; init; }
    public int Anio { get; init; }
    public int Mes { get; init; }
    public string Descripcion { get; init; } = string.Empty;
    public string Estado { get; init; } = string.Empty;
    public DateTime FechaCreacion { get; init; }
    public DateTime? FechaCierre { get; init; }
    public string NombreMes { get; init; } = string.Empty;

    /// <summary>«MM/AAAA», como el período de FoxPro.</summary>
    public string Periodo { get; init; } = string.Empty;
    public DateTime? FechaVencimiento { get; init; }
    public decimal? TipoCambio { get; init; }
    public DateTime? FechaEmision { get; init; }

    /// <summary>Filas declaradas, cuántas ya tienen el pago a SUNAT y el tributo total.</summary>
    public int Filas { get; init; }
    public int Pagadas { get; init; }
    public decimal TotalTributo { get; init; }
}

public sealed class CrearPeriodoDto
{
    public int Anio { get; init; }
    public int Mes { get; init; }
    public string Descripcion { get; init; } = string.Empty;
    public DateTime? FechaVencimiento { get; init; }
    public decimal? TipoCambio { get; init; }
}

public sealed class ActualizarPeriodoDto
{
    public DateTime? FechaVencimiento { get; init; }
    public decimal? TipoCambio { get; init; }
}

public sealed class ArrendamientoDto
{
    public int ArrendamientoId { get; init; }
    public int? Reg { get; init; }
    public string Tienda { get; init; } = string.Empty;
    public string Nombre { get; init; } = string.Empty;
    public string Piso { get; init; } = string.Empty;
    public string Documento { get; init; } = string.Empty;
    public decimal? Metraje { get; init; }
    public string Upe { get; init; } = string.Empty;
    public string Moneda { get; init; } = string.Empty;
    public decimal Monto { get; init; }
    public decimal TipoCambio { get; init; }
    public decimal Porcentaje { get; init; }
    public decimal MontoBruto { get; init; }
    public decimal IGV { get; init; }
    public decimal MontoNeto { get; init; }
    public decimal ImpuestoRenta { get; init; }
    public string NumeroOrden { get; init; } = string.Empty;
    public DateTime? FechaPago { get; init; }
    public decimal Interes { get; init; }
    public decimal ImportePagado { get; init; }
    public bool TienePago { get; init; }
    public string Estado { get; init; } = string.Empty;
    public DateTime FechaCalculo { get; init; }
}

public sealed class ResumenImpuestoPeriodoDto
{
    public PeriodoImpuestoDto Periodo { get; init; } = null!;
    public IReadOnlyList<ArrendamientoDto> Detalle { get; init; } = [];
    public decimal TotalMontoBruto { get; init; }
    public decimal TotalIGV { get; init; }
    public decimal TotalMontoNeto { get; init; }
    public decimal TotalImpuestoRenta { get; init; }
    public decimal TotalInteres { get; init; }
    public decimal TotalImportePagado { get; init; }
    public int CantidadTiendas { get; init; }
    public int CantidadPagadas { get; init; }
}

/// <summary>
/// Lo que muestra «Generar Impuesto» antes de grabar (arren.scx): los contratos vigentes con el
/// cálculo hecho con el tipo de cambio elegido. Todos entran marcados, como en FoxPro.
/// </summary>
public sealed class PropuestaImpuestoDto
{
    public PeriodoImpuestoDto Periodo { get; init; } = null!;
    public decimal TipoCambio { get; init; }

    /// <summary>Compra SUNAT al cierre del mes (o la última registrada), como referencia.</summary>
    public decimal? TipoCambioSunat { get; init; }
    public decimal PorcentajeRenta { get; init; }
    public decimal PorcentajeIGV { get; init; }
    public DateTime FechaEmision { get; init; }

    /// <summary>Filas que ya están grabadas en el período y cuántas tienen el pago registrado.</summary>
    public int FilasGrabadas { get; init; }
    public int FilasPagadas { get; init; }
    public IReadOnlyList<PropuestaFilaDto> Filas { get; init; } = [];
}

public sealed class PropuestaFilaDto
{
    public int Reg { get; init; }
    public string Tienda { get; init; } = string.Empty;
    public string Piso { get; init; } = string.Empty;
    public string Nombre { get; init; } = string.Empty;
    public string Documento { get; init; } = string.Empty;
    public decimal? Metraje { get; init; }
    public string Upe { get; init; } = string.Empty;
    public string Moneda { get; init; } = string.Empty;
    public decimal Monto { get; init; }
    public decimal TipoCambio { get; init; }
    public decimal BaseSoles { get; init; }
    public decimal Igv { get; init; }
    public decimal Neto { get; init; }
    public decimal Tributo { get; init; }
    public bool Marcada { get; init; } = true;

    /// <summary>
    /// El contrato terminó antes del mes y nadie lo renovó ni lo cerró: sigue «ACTUAL» y entra en la declaración, como en
    /// FoxPro. La pantalla lo avisa para que la oficina lo renueve o lo cierre (revisión funcional del 07/12/2026).
    /// </summary>
    public bool VencidoSinRenovar { get; init; }
    public DateTime? FechaFin { get; init; }
}

/// <summary>«Grabar» de Generar Impuesto: los contratos marcados, el TC y la fecha de emisión.</summary>
public sealed class GrabarImpuestoDto
{
    public decimal TipoCambio { get; init; }
    public DateTime? FechaEmision { get; init; }
    public IReadOnlyList<int> Regs { get; init; } = [];
}

/// <summary>Una fila de «Datos de SUNAT» (cuadro2.scx). ArrendamientoId 0 = línea nueva.</summary>
public sealed class FilaSunatDto
{
    public int ArrendamientoId { get; init; }
    public string Tienda { get; init; } = string.Empty;
    public string Piso { get; init; } = string.Empty;
    public string Nombre { get; init; } = string.Empty;
    public string Documento { get; init; } = string.Empty;
    public string Moneda { get; init; } = "SOLES";
    public decimal Monto { get; init; }
    public decimal TipoCambio { get; init; }

    /// <summary>Base en soles («Monto alquiler»).</summary>
    public decimal MontoBruto { get; init; }

    /// <summary>Tributo resultante.</summary>
    public decimal ImpuestoRenta { get; init; }
    public decimal Interes { get; init; }
    public decimal ImportePagado { get; init; }
    public DateTime? FechaPago { get; init; }
    public string NumeroOrden { get; init; } = string.Empty;
}

public sealed class GuardarSunatDto
{
    public IReadOnlyList<FilaSunatDto> Filas { get; init; } = [];
}

/// <summary>Reporte de Impuestos del año por tienda (rimpuesto.FRX de FoxPro).</summary>
public sealed class ReporteAnualImpuestoDto
{
    public int Anio { get; init; }
    public IReadOnlyList<ReporteAnualFilaDto> Filas { get; init; } = [];
    public decimal TotalMontoBruto { get; init; }
    public decimal TotalImpuestoRenta { get; init; }
    public decimal TotalInteres { get; init; }
    public decimal TotalImportePagado { get; init; }
}

public sealed class ReporteAnualFilaDto
{
    public string Tienda { get; init; } = string.Empty;
    public string Piso { get; init; } = string.Empty;
    public string Nombre { get; init; } = string.Empty;
    public string Documento { get; init; } = string.Empty;
    public int Mes { get; init; }
    public string Periodo { get; init; } = string.Empty;
    public string Moneda { get; init; } = string.Empty;
    public decimal Monto { get; init; }
    public decimal TipoCambio { get; init; }
    public decimal MontoBruto { get; init; }
    public decimal ImpuestoRenta { get; init; }
    public decimal Interes { get; init; }
    public decimal ImportePagado { get; init; }
    public DateTime? FechaPago { get; init; }
    public string NumeroOrden { get; init; } = string.Empty;
}
