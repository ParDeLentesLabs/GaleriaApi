namespace GaleriaApi.Application.Dtos;

/// <summary>
/// Situación Actual de un contrato, calculada al pedirla. Los importes van en la moneda del
/// contrato: los de soles en las columnas «Soles» y los de dólares en las de «Dolares».
/// </summary>
public sealed class SituacionActualDto
{
    /// <summary>El PadronId del contrato.</summary>
    public int Id { get; init; }
    public int EmpresaId { get; init; }
    public int PadronId { get; init; }
    public string Tienda { get; init; } = string.Empty;
    public int Reg { get; init; }
    public string Nombre { get; init; } = string.Empty;
    public decimal Area { get; init; }
    public string? Situacion { get; init; }
    public string? EstadoContrato { get; init; }
    public string? Activo { get; init; }
    public DateTime? FechaInicio { get; init; }
    public DateTime? FechaFin { get; init; }
    public int Meses { get; init; }
    public decimal Mensual { get; init; }
    public decimal TotalSoles { get; init; }
    public decimal TotalDolares { get; init; }
    public decimal ACuenta { get; init; }
    public decimal SaldoSoles { get; init; }
    public decimal SaldoDolares { get; init; }
    public decimal R1 { get; init; }
    public decimal R2 { get; init; }
    public decimal R3 { get; init; }
    public decimal R3Soles { get; init; }
    public decimal R3Dolares { get; init; }
    public int Periodo { get; init; }
    public DateTime? Vencimiento { get; init; }
    public DateTime? ProximoVencimiento { get; init; }
    public string Estado { get; init; } = string.Empty;
    public DateTime CreatedAt { get; init; }
    public string? Moneda { get; init; }

    /// <summary>CUOTAS o CONTRATO (sin cuotas: meses × mensual, como FoxPro).</summary>
    public string Origen { get; init; } = string.Empty;
    public int Cuotas { get; init; }
    public int CuotasVencidas { get; init; }

    public string? Piso { get; init; }
    public int? PisoOrden { get; init; }
    public string? Dni { get; init; }
    public string? Ruc { get; init; }
    public int? InquilinoId { get; init; }
    public string? RepresentanteLegal { get; init; }
    public string? Telefono { get; init; }
    public string? CancelaAlquiler { get; init; }
    public string? CancelaMantenimiento { get; init; }

    public decimal TotalMantenimiento { get; init; }
    public decimal ACuentaMantenimiento { get; init; }
    public decimal SaldoMantenimiento { get; init; }

    /// <summary>Último memorándum de alquiler que recibió el contrato y lo que se le reclamó.</summary>
    public string? MemoNumero { get; init; }
    public DateTime? MemoFecha { get; init; }
    public decimal MemoSoles { get; init; }
    public decimal MemoDolares { get; init; }
}

/// <summary>Contratos del cliente y de su tienda.</summary>
public sealed class HistorialContratosDto
{
    public int PadronId { get; init; }
    public string Tienda { get; init; } = string.Empty;
    public string Nombre { get; init; } = string.Empty;
    public string? Dni { get; init; }
    public string? Ruc { get; init; }
    public IReadOnlyList<ContratoHistorialDto> Contratos { get; init; } = [];
    public IReadOnlyList<MemorandumRecibidoDto> Memorandums { get; init; } = [];
}

public sealed class ContratoHistorialDto
{
    public SituacionActualDto Situacion { get; init; } = new();
    public bool MismoCliente { get; init; }
    public bool MismaTienda { get; init; }
    public int? RenovadoDesdePadronId { get; init; }
    public int? RenovadoDesdeReg { get; init; }
    public int? RenovadoEnPadronId { get; init; }
    public int? RenovadoEnReg { get; init; }
    public DateTime? FechaRenovacion { get; init; }
    public string? UsuarioRenovacion { get; init; }
}

public sealed class MemorandumRecibidoDto
{
    public int MemorandumEmisionId { get; init; }
    public string Tipo { get; init; } = string.Empty;
    public string Numero { get; init; } = string.Empty;
    public DateTime Fecha { get; init; }
    public string? Periodo { get; init; }
    public string? Tiendas { get; init; }
    public decimal TotalSoles { get; init; }
    public decimal TotalDolares { get; init; }
}
