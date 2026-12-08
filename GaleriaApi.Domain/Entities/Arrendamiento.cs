namespace GaleriaApi.Domain.Entities;

/// <summary>
/// Una fila declarada del impuesto de arrendamiento de un período (arren.DBF de FoxPro): el
/// contrato, lo que se declaró y, cuando se paga, los datos del pago a SUNAT.
/// </summary>
public sealed class Arrendamiento
{
    public int ArrendamientoId { get; set; }
    public int EmpresaId { get; set; }
    public int PeriodoId { get; set; }
    public int? Reg { get; set; }
    public string Tienda { get; set; } = string.Empty;
    public string Nombre { get; set; } = string.Empty;
    public string Piso { get; set; } = string.Empty;

    /// <summary>RUC del inquilino, o su DNI si no tiene RUC.</summary>
    public string Documento { get; set; } = string.Empty;
    public decimal? Metraje { get; set; }
    public string Upe { get; set; } = string.Empty;

    /// <summary>SOLES o DOLARES, la del contrato.</summary>
    public string Moneda { get; set; } = "SOLES";

    /// <summary>Pago mensual del contrato en su moneda.</summary>
    public decimal Monto { get; set; }
    public decimal TipoCambio { get; set; }
    public decimal Porcentaje { get; set; }

    /// <summary>Base en soles enteros (el «Soles» o «Monto alquiler» de FoxPro).</summary>
    public decimal MontoBruto { get; set; }
    public decimal IGV { get; set; }
    public decimal MontoNeto { get; set; }

    /// <summary>Tributo resultante (el «Impuesto» de FoxPro).</summary>
    public decimal ImpuestoRenta { get; set; }

    // ── Pago a SUNAT (cuadro2.scx) ──────────────────────────────────────
    public string NumeroOrden { get; set; } = string.Empty;
    public DateTime? FechaPago { get; set; }
    public decimal Interes { get; set; }
    public decimal ImportePagado { get; set; }

    /// <summary>CALCULADO (desde el contrato) o MANUAL (línea agregada a mano).</summary>
    public string Estado { get; set; } = "CALCULADO";
    public DateTime FechaCalculo { get; set; }

    /// <summary>Posición en el orden físico de los pisos al grabar (orden_p de FoxPro).</summary>
    public int? Orden { get; set; }

    /// <summary>
    /// Pagada = tiene fecha de pago o Nº de orden. El importe solo no basta: FoxPro lo rellenaba
    /// al recalcular (tributo + interés) aunque todavía no se hubiera pagado.
    /// </summary>
    public bool TienePago => !string.IsNullOrWhiteSpace(NumeroOrden) || FechaPago.HasValue;
}

/// <summary>Contrato vigente que entra en la declaración del impuesto (el padrón en ACTUAL).</summary>
public sealed class ContratoImpuesto
{
    public int Reg { get; set; }
    public string Tienda { get; set; } = string.Empty;
    public string Piso { get; set; } = string.Empty;
    public string Nombre { get; set; } = string.Empty;
    public string Documento { get; set; } = string.Empty;
    public decimal? Metraje { get; set; }
    public string Upe { get; set; } = string.Empty;
    public string Moneda { get; set; } = "SOLES";
    public decimal PagoMensual { get; set; }
    public DateTime? FechaFin { get; set; }
}
