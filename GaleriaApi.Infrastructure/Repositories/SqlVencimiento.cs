using GaleriaApi.Domain.Services;

namespace GaleriaApi.Infrastructure.Repositories;

/// <summary>
/// Cuándo una deuda cuenta como vencida en Deudores y en Deudas de Mantenimiento. FoxPro
/// (cta_cte.scx, botón DEUDORES) tomaba solo los cargos con <c>F_FINAL &lt; DATE()</c>: el
/// alquiler cuando termina el período de la cuota. Los cargos de la web sin fin de período
/// (mantenimiento, energía) cuentan desde su vencimiento, como ya se hacía con CtaCte. La fecha
/// es la de Lima: el servidor está en UTC y desde las 19:00 ya era "mañana".
/// </summary>
internal static class SqlVencimiento
{
    /// <summary>Cuota de Movimiento (alias <paramref name="m"/>) vencida al día de hoy en Lima.</summary>
    public static string CuotaVencida(string m) => $"""
        (CASE WHEN UPPER(LTRIM(RTRIM(ISNULL({m}.Grupo, '')))) = 'ALQUILER'
              THEN ISNULL({m}.FFinal, ISNULL({m}.FechaVen1, {m}.Fecha))
              ELSE ISNULL({m}.FechaVen1, {m}.Fecha) END) < {HoraPeru.SqlHoy}
        """;

    /// <summary>Cargo de CtaCte (alias <paramref name="cc"/>) vencido al día de hoy en Lima.</summary>
    public static string CargoVencido(string cc) => $"ISNULL({cc}.FFinal, {cc}.FechaVen) < {HoraPeru.SqlHoy}";
}
