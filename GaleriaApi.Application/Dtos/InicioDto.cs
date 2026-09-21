namespace GaleriaApi.Application.Dtos;

/// <summary>
/// Tablero de inicio. Cada sección es nula si el rol del usuario no tiene el módulo que la
/// respalda, y los pendientes solo traen lo que el usuario puede resolver.
/// </summary>
public sealed class InicioResumenDto
{
    public DateTime Hoy { get; init; }
    public int Anio { get; init; }
    public int Mes { get; init; }
    public string NombreMes { get; init; } = string.Empty;
    public InicioCajaDto? Caja { get; init; }
    public InicioDeudasDto? Deudas { get; init; }
    public InicioContratosDto? Contratos { get; init; }
    public IReadOnlyList<InicioPendienteDto> Pendientes { get; init; } = [];
}

/// <summary>Caja del mes, con la misma cuenta que Movimiento de Caja (ingresos, salidas y saldo).</summary>
public sealed class InicioCajaDto
{
    public decimal HoyIngresoSoles { get; init; }
    public decimal HoyIngresoDolares { get; init; }
    public int HoyRecibos { get; init; }
    public decimal MesIngresoSoles { get; init; }
    public decimal MesIngresoDolares { get; init; }
    public decimal MesSalidaSoles { get; init; }
    public decimal MesSalidaDolares { get; init; }
    public decimal SaldoSoles { get; init; }
    public decimal SaldoDolares { get; init; }
    public IReadOnlyList<InicioMovimientoDto> Ultimos { get; init; } = [];
}

public sealed class InicioMovimientoDto
{
    public DateTime Fecha { get; init; }
    public string Recibo { get; init; } = string.Empty;
    /// <summary>INGRESO o SALIDA.</summary>
    public string Tipo { get; init; } = string.Empty;
    public string Tienda { get; init; } = string.Empty;
    public string Descripcion { get; init; } = string.Empty;
    public string Moneda { get; init; } = string.Empty;
    public decimal Monto { get; init; }
}

/// <summary>Lo vencido sin pagar, con la misma regla que Lista de Deudores.</summary>
public sealed class InicioDeudasDto
{
    public int Inquilinos { get; init; }
    public decimal Soles { get; init; }
    public decimal Dolares { get; init; }
    public IReadOnlyList<InicioDeudorDto> Mayores { get; init; } = [];
}

public sealed class InicioDeudorDto
{
    public string Tienda { get; init; } = string.Empty;
    public string Piso { get; init; } = string.Empty;
    public string Nombre { get; init; } = string.Empty;
    public decimal Soles { get; init; }
    public decimal Dolares { get; init; }
}

public sealed class InicioContratosDto
{
    /// <summary>Tiendas del catálogo y cuántas tienen un contrato en ACTUAL.</summary>
    public int Tiendas { get; init; }
    public int Ocupadas { get; init; }
    public decimal Ocupacion { get; init; }
    public int PorVencer { get; init; }
    /// <summary>Contratos en ACTUAL con la fecha de fin ya pasada: falta renovarlos.</summary>
    public int VencidosSinRenovar { get; init; }
    public IReadOnlyList<InicioVencimientoDto> Proximos { get; init; } = [];
}

public sealed class InicioVencimientoDto
{
    public string Tienda { get; init; } = string.Empty;
    public string Nombre { get; init; } = string.Empty;
    public DateTime? Fecha { get; init; }
    public int Dias { get; init; }
}

/// <summary>Una tarea del mes: «ok», «pendiente», «alerta» o «info», con la pantalla que la resuelve.</summary>
public sealed class InicioPendienteDto
{
    public string Clave { get; init; } = string.Empty;
    public string Titulo { get; init; } = string.Empty;
    public string Detalle { get; init; } = string.Empty;
    public string Estado { get; init; } = string.Empty;
    public string Ruta { get; init; } = string.Empty;
}
