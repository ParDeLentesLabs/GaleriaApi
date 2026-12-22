using GaleriaApi.Domain.Services;

namespace GaleriaApi.Infrastructure.Repositories;

/// <summary>
/// Cuándo una deuda cuenta como vencida, en todo el sistema (Deudores, Deudas de Mantenimiento, Historial, el tablero de
/// inicio y, con la misma fecha, la Situación Actual y el memorándum). Desde el 10/12/2026 (P-02) es una sola regla: la
/// cuota vence cuando pasa su fecha de vencimiento (<c>FechaVen1</c>; sin ella, el inicio del período y, sin este, la
/// fecha de la cuota), también el alquiler. Antes Deudores tomaba el alquiler vencido recién al terminar el período
/// (<c>FFinal</c>, como el botón DEUDORES de FoxPro) y la Situación Actual al empezar: el mismo inquilino salía moroso en
/// una pantalla y al día en otra. La fecha es la de Lima: el servidor está en UTC y desde las 19:00 ya era "mañana".
/// </summary>
internal static class SqlVencimiento
{
    /// <summary>Fecha de vencimiento de una cuota de Movimiento (alias <paramref name="m"/>), la misma de la Situación Actual.</summary>
    public static string FechaVencimientoCuota(string m) => $"COALESCE({m}.FechaVen1, {m}.FInicio, {m}.Fecha)";

    /// <summary>Cuota de Movimiento (alias <paramref name="m"/>) vencida al día de hoy en Lima.</summary>
    public static string CuotaVencida(string m) => $"{FechaVencimientoCuota(m)} < {HoraPeru.SqlHoy}";

    /// <summary>Cargo de CtaCte (alias <paramref name="cc"/>) vencido al día de hoy en Lima: su fecha de vencimiento.</summary>
    public static string CargoVencido(string cc) => $"COALESCE({cc}.FechaVen, {cc}.FFinal) < {HoraPeru.SqlHoy}";
}
