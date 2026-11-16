namespace GaleriaApi.Domain.Entities;

public sealed class PeriodoImpuesto
{
    public int PeriodoId { get; set; }
    public int EmpresaId { get; set; }
    public int Anio { get; set; }
    public int Mes { get; set; }
    public string Descripcion { get; set; } = string.Empty;
    public string Estado { get; set; } = "ABIERTO";
    public DateTime FechaCreacion { get; set; }
    public DateTime? FechaCierre { get; set; }

    /// <summary>Fecha límite de pago a SUNAT (periodo.DBF de FoxPro, «VCTO.»).</summary>
    public DateTime? FechaVencimiento { get; set; }

    /// <summary>Tipo de cambio con que se declaró el período; vacío = el de SUNAT al fin de mes.</summary>
    public decimal? TipoCambio { get; set; }

    /// <summary>Fecha de emisión de la declaración (arren.fecha_emi).</summary>
    public DateTime? FechaEmision { get; set; }

    // Solo en el listado: filas declaradas, cuántas tienen el pago a SUNAT y el tributo total.
    public int Filas { get; set; }
    public int Pagadas { get; set; }
    public decimal TotalTributo { get; set; }
}
