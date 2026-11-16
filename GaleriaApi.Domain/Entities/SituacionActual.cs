namespace GaleriaApi.Domain.Entities;

/// <summary>
/// Situación Actual de un contrato (tienda + Reg), calculada al consultarla desde sus cuotas y
/// pagos; los contratos antiguos sin cuotas, con meses × mensual como FoxPro. Ver
/// <see cref="Services.SituacionActualCalculo"/>.
/// </summary>
public sealed class SituacionActual
{
    public int SituacionActualId { get; set; }
    public int EmpresaId { get; set; }
    public int PadronId { get; set; }
    public string Tienda { get; set; } = string.Empty;
    public int Reg { get; set; }
    public string Nombre { get; set; } = string.Empty;
    public decimal Area { get; set; }
    public string? Situacion { get; set; }
    public string? EstadoContrato { get; set; }
    public string? Activo { get; set; }
    public DateTime? FechaInicio { get; set; }
    public DateTime? FechaFin { get; set; }
    public int Meses { get; set; }
    public decimal Mensual { get; set; }
    public decimal TotalSoles { get; set; }
    public decimal TotalDolares { get; set; }
    public decimal ACuenta { get; set; }
    public decimal SaldoSoles { get; set; }
    public decimal SaldoDolares { get; set; }
    public decimal R1 { get; set; }
    public decimal R2 { get; set; }
    public decimal R3 { get; set; }
    public decimal R3Soles { get; set; }
    public decimal R3Dolares { get; set; }
    public int Periodo { get; set; }
    public DateTime? Vencimiento { get; set; }
    public DateTime? ProximoVencimiento { get; set; }
    public string Estado { get; set; } = string.Empty;
    public DateTime CreatedAt { get; set; }
    public string? Moneda { get; set; }

    /// <summary>CUOTAS o CONTRATO (sin cuotas: meses × mensual).</summary>
    public string Origen { get; set; } = string.Empty;
    public int Cuotas { get; set; }
    public int CuotasVencidas { get; set; }

    public string? Piso { get; set; }
    public int? PisoOrden { get; set; }
    public string? Dni { get; set; }
    public string? Ruc { get; set; }
    public int? InquilinoId { get; set; }
    public string? RepresentanteLegal { get; set; }
    public string? Telefono { get; set; }
    public string? CancelaAlquiler { get; set; }
    public string? CancelaMantenimiento { get; set; }

    /// <summary>
    /// Último memorándum de alquiler que recibió este contrato: número, fecha y lo que se le
    /// reclamó entonces. Sirve para no repetir el reclamo y para saber si algo cambió desde
    /// esa carta (una renovación, meses nuevos o un pago).
    /// </summary>
    public string? MemoNumero { get; set; }
    public DateTime? MemoFecha { get; set; }
    public decimal MemoSoles { get; set; }
    public decimal MemoDolares { get; set; }

    /// <summary>Mantenimiento del contrato (siempre en soles): cuotas y cargos heredados de CtaCte.</summary>
    public decimal TotalMantenimiento { get; set; }
    public decimal ACuentaMantenimiento { get; set; }
    public decimal SaldoMantenimiento { get; set; }
}
