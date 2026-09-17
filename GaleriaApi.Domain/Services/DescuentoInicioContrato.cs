namespace GaleriaApi.Domain.Services;

/// <summary>Cuota de mantenimiento de un contrato, con lo que se le pagó y lo que ya se le descontó.</summary>
public sealed record CuotaDescontable(
    int CuotaId,
    int Mes,
    int Anno,
    decimal Monto,
    decimal Pagado,
    bool Cancelada,
    decimal Descontado)
{
    public int Periodo => Anno * 100 + Mes;

    /// <summary>Lo que falta cobrar de la cuota.</summary>
    public decimal Saldo => Cancelada ? 0m : Math.Max(0m, Monto - Pagado);

    /// <summary>Importe con el que se generó la cuota, antes de cualquier descuento.</summary>
    public decimal MontoOriginal => Monto + Descontado;
}

public enum EstadoDescuentoInicio
{
    /// <summary>Hay una cuota pendiente que puede recibir el descuento.</summary>
    PorAplicar,
    /// <summary>El descuento ya está aplicado.</summary>
    Aplicado,
    /// <summary>No se generó el mantenimiento del mes de inicio.</summary>
    SinMantenimiento,
    /// <summary>El mantenimiento del mes ya se cobró y no hay una cuota posterior pendiente que lo cubra.</summary>
    SinDeudaPendiente,
}

/// <summary>
/// Descuento por inicio de contrato a mitad de mes (formulario dscto de FoxPro).
/// <para>El mantenimiento del mes se genera completo; al inquilino que entra el día D se le
/// descuentan los D−1 días que no ocupó la tienda: (D−1) × mantenimiento ÷ días del mes.
/// FoxPro guardaba el descuento en la tabla dscto y Cobranza lo sumaba como abono al
/// mantenimiento del contrato. Aquí se rebaja la cuota de mantenimiento que se cobra.</para>
/// <para>La regla vive aparte del repositorio para probarla sin base de datos.</para>
/// </summary>
public static class DescuentoInicioContrato
{
    /// <summary>Tolerancia de redondeo al comparar importes (medio céntimo).</summary>
    public const decimal Tolerancia = DistribucionPagoCuotas.Tolerancia;

    public static int PeriodoDe(DateTime fecha) => fecha.Year * 100 + fecha.Month;

    /// <summary>Días del mes en que la tienda no estuvo ocupada por el contrato.</summary>
    public static int DiasSinOcupar(DateTime fechaInicio) => Math.Max(0, fechaInicio.Day - 1);

    /// <summary>Mantenimiento del mes de inicio, tal como se generó.</summary>
    public static decimal MantenimientoDelMes(IEnumerable<CuotaDescontable> cuotas, DateTime fechaInicio)
    {
        var periodo = PeriodoDe(fechaInicio);
        return cuotas.Where(c => c.Periodo == periodo).Sum(c => c.MontoOriginal);
    }

    /// <summary>(D−1) × mantenimiento ÷ días del mes, redondeado al céntimo.</summary>
    public static decimal Sugerido(decimal mantenimientoMes, DateTime fechaInicio)
    {
        if (mantenimientoMes <= 0) return 0m;
        var diasMes = DateTime.DaysInMonth(fechaInicio.Year, fechaInicio.Month);
        return Math.Round(DiasSinOcupar(fechaInicio) * mantenimientoMes / diasMes, 2, MidpointRounding.AwayFromZero);
    }

    /// <summary>
    /// Cuota que recibe el descuento completo: la del mes de inicio o, si ya se cobró, la
    /// siguiente cuota de mantenimiento pendiente. Una cuota sin pagos tiene que quedar con
    /// saldo (no se deja en cero una cuota que nadie pagó); una con pagos parciales puede
    /// quedar saldada, y entonces se cancela con su último recibo.
    /// </summary>
    public static CuotaDescontable? Destino(
        IEnumerable<CuotaDescontable> cuotas, DateTime fechaInicio, decimal descuento)
    {
        if (descuento <= 0) return null;
        var periodo = PeriodoDe(fechaInicio);

        return cuotas
            .Where(c => c.Periodo >= periodo && !c.Cancelada)
            .OrderBy(c => c.Periodo)
            .ThenBy(c => c.CuotaId)
            .FirstOrDefault(c => PuedeAbsorber(c, descuento));
    }

    /// <summary>Si al aplicar el descuento la cuota queda saldada.</summary>
    public static bool QuedaSaldada(CuotaDescontable cuota, decimal descuento)
        => cuota.Saldo - descuento <= Tolerancia;

    private static bool PuedeAbsorber(CuotaDescontable c, decimal descuento)
    {
        if (c.Saldo - descuento > Tolerancia) return true;
        return c.Pagado > 0 && Math.Abs(c.Saldo - descuento) <= Tolerancia;
    }

    /// <summary>
    /// Valida el importe pedido para un contrato. Devuelve el mensaje de error o null si se
    /// puede aplicar.
    /// </summary>
    public static string? Validar(decimal descuento, decimal mantenimientoMes)
    {
        if (descuento <= 0)
            return "El descuento debe ser mayor que cero.";
        if (decimal.Round(descuento, 2) != descuento)
            return "El descuento admite como máximo dos decimales.";
        if (mantenimientoMes <= 0)
            return "No hay mantenimiento generado en el mes de inicio.";
        if (descuento > mantenimientoMes)
            return $"El descuento no puede pasar el mantenimiento del mes (S/ {mantenimientoMes:0.00}).";
        return null;
    }

    public static EstadoDescuentoInicio Estado(
        IReadOnlyCollection<CuotaDescontable> cuotas, DateTime fechaInicio, decimal descuento, bool aplicado)
    {
        if (aplicado) return EstadoDescuentoInicio.Aplicado;
        if (MantenimientoDelMes(cuotas, fechaInicio) <= 0) return EstadoDescuentoInicio.SinMantenimiento;
        return Destino(cuotas, fechaInicio, descuento) is null
            ? EstadoDescuentoInicio.SinDeudaPendiente
            : EstadoDescuentoInicio.PorAplicar;
    }
}
