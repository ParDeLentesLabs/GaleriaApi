namespace GaleriaApi.Application.Dtos;

public sealed class MovimientoCajaDto
{
    public string Recibo { get; init; } = string.Empty;
    public DateTime Fecha { get; init; }
    public string Op { get; init; } = string.Empty;
    public string Tienda { get; init; } = string.Empty;
    public string Concepto { get; init; } = string.Empty;
    public string Grupo { get; init; } = string.Empty;
    public decimal MontoS { get; init; }
    public decimal MontoD { get; init; }
    public string Moneda { get; init; } = string.Empty;
    public string? Obs { get; init; }
    public string Afiliado { get; init; } = string.Empty;
    public string Usuario { get; init; } = string.Empty;
}

public sealed class ReciboAnuladoDto
{
    public string Recibo { get; init; } = string.Empty;
    public DateTime Fecha { get; init; }
    public string Tienda { get; init; } = string.Empty;
    public string Concepto { get; init; } = string.Empty;
    public string Grupo { get; init; } = string.Empty;
    public decimal MontoS { get; init; }
    public decimal MontoD { get; init; }
    public string Moneda { get; init; } = string.Empty;
    public string Afiliado { get; init; } = string.Empty;
    public string Usuario { get; init; } = string.Empty;
    public DateTime? FechaAnulacion { get; init; }
}

public sealed class FechaVencimientoDto
{
    public string Tienda { get; init; } = string.Empty;
    public string Nombre { get; init; } = string.Empty;
    public string Piso { get; init; } = string.Empty;
    public DateTime? FechaVencimiento { get; init; }
    public int DiasRestantes { get; init; }
    public string Estado { get; init; } = string.Empty;
    public string? DNI { get; init; }
    public string? Telefono { get; init; }
}

public sealed class DetalleGastoDto
{
    public string Recibo { get; init; } = string.Empty;
    public DateTime Fecha { get; init; }
    public string Documento { get; init; } = string.Empty;
    public string Afiliado { get; init; } = string.Empty;
    public string DNI { get; init; } = string.Empty;
    public string Concepto { get; init; } = string.Empty;
    public decimal MontoS { get; init; }
    public decimal MontoD { get; init; }
    public string Moneda { get; init; } = string.Empty;
    public string? Obs { get; init; }
    public string Usuario { get; init; } = string.Empty;
}

public sealed class DeudaMantenimientoDto
{
    public string Tienda { get; init; } = string.Empty;
    public string Nombre { get; init; } = string.Empty;
    public string Piso { get; init; } = string.Empty;
    public decimal SaldoSoles { get; init; }
    public decimal SaldoDolares { get; init; }
    public string Concepto { get; init; } = string.Empty;
    public DateTime? FechaVencimiento { get; init; }
}

public sealed class AcumuladoMesDto
{
    public int Anio { get; init; }
    public int Mes { get; init; }
    public string Grupo { get; init; } = string.Empty;
    public decimal TotalSoles { get; init; }
    public decimal TotalDolares { get; init; }
    public int Cantidad { get; init; }
}
