namespace GaleriaApi.Infrastructure.Repositories;

/// <summary>Fragmentos SQL para leer importes de Movimiento igual en todos los reportes.</summary>
internal static class SqlMontos
{
    /// <summary>
    /// Importe de una cuota (alias <paramref name="m"/>) en su moneda: la columna de su moneda y la
    /// otra de respaldo para los registros antiguos. Es la regla de Cobranza.
    /// </summary>
    public static string Cuota(string m) => $"""
        CASE WHEN UPPER(ISNULL({m}.Moneda,'SOLES')) = 'SOLES'
             THEN ISNULL({m}.MontoS, ISNULL({m}.MontoD, 0))
             ELSE ISNULL(NULLIF({m}.MontoD, 0), ISNULL({m}.MontoS, 0)) END
        """;

    /// <summary>1 si la moneda de la columna es dólares, con las mismas variantes que <c>Monedas.Normalizar</c>.</summary>
    public static string EsDolares(string columna) => $"""
        CASE WHEN UPPER(LTRIM(RTRIM(ISNULL({columna}, '')))) LIKE 'D%'
               OR UPPER(LTRIM(RTRIM(ISNULL({columna}, '')))) LIKE 'US%'
               OR UPPER(LTRIM(RTRIM(ISNULL({columna}, '')))) IN ('ME', '$')
             THEN 1 ELSE 0 END
        """;

    // ── Ingresos: una sola regla para todos los reportes (I-01 del CODIGO 123) ───────────────────
    //
    // Un recibo cuenta en la moneda en que entró a la caja, como en FoxPro (saldos.scx) y en
    // Movimiento de Caja. El recibo en dólares que el inquilino pagó en soles (Soles > 0) es un
    // ingreso en soles por esos soles; sus dólares quedan solo como dato («US$ cobrados en soles»).
    // Un recibo anulado no es ingreso. Antes el Acumulado de ingresos (y con él Ventas y Ganancias)
    // y el Reporte por concepto contaban esos recibos en dólares y daban otro total que la Caja y el
    // tablero. Caja, tablero, Acumulado de ingresos y el historial de recibos (Detalle de ingresos,
    // Reporte por concepto, Control de cobranza) leen estas expresiones: si cambia la regla, cambia
    // en todos a la vez.

    /// <summary>1 si el recibo (alias <paramref name="m"/>) está anulado: <c>Estado = 0</c> o con fecha de anulación.</summary>
    public static string ReciboAnulado(string m) =>
        $"(CASE WHEN ISNULL({m}.Estado, 1) = 0 OR {m}.FechaAnu IS NOT NULL THEN 1 ELSE 0 END)";

    /// <summary>Soles que el recibo metió a la caja: los recibos en soles y los en dólares pagados en soles.</summary>
    public static string IngresoSoles(string m) => $"""
        (CASE WHEN {ReciboAnulado(m)} = 1 THEN 0
              WHEN {EsDolares($"{m}.Moneda")} = 0 THEN COALESCE(NULLIF({m}.MontoS, 0), {m}.MontoD, 0)
              WHEN ISNULL({m}.Soles, 0) > 0 THEN {m}.Soles
              ELSE 0 END)
        """;

    /// <summary>Dólares que el recibo metió a la caja: solo los recibos en dólares pagados en dólares.</summary>
    public static string IngresoDolares(string m) => $"""
        (CASE WHEN {ReciboAnulado(m)} = 1 THEN 0
              WHEN {EsDolares($"{m}.Moneda")} = 1 AND ISNULL({m}.Soles, 0) <= 0
                   THEN COALESCE(NULLIF({m}.MontoD, 0), {m}.MontoS, 0)
              ELSE 0 END)
        """;

    /// <summary>Dólares de un recibo en dólares que se pagó en soles (dato informativo; ya cuentan como soles).</summary>
    public static string DolaresCobradosEnSoles(string m) => $"""
        (CASE WHEN {ReciboAnulado(m)} = 1 THEN 0
              WHEN {EsDolares($"{m}.Moneda")} = 1 AND ISNULL({m}.Soles, 0) > 0 THEN ISNULL({m}.MontoD, 0)
              ELSE 0 END)
        """;

    /// <summary>
    /// Soles que el recibo metería a la caja SI estuviera vigente: la misma regla que <see cref="IngresoSoles"/> sin mirar si está anulado.
    /// Sirve para decir cuánto se anuló (el reporte de Cobros y Anulaciones).
    /// </summary>
    public static string IngresoSolesDelRecibo(string m) => $"""
        (CASE WHEN {EsDolares($"{m}.Moneda")} = 0 THEN COALESCE(NULLIF({m}.MontoS, 0), {m}.MontoD, 0)
              WHEN ISNULL({m}.Soles, 0) > 0 THEN {m}.Soles
              ELSE 0 END)
        """;

    /// <summary>Dólares que el recibo metería a la caja si estuviera vigente: la misma regla que <see cref="IngresoDolares"/> sin mirar si está anulado.</summary>
    public static string IngresoDolaresDelRecibo(string m) => $"""
        (CASE WHEN {EsDolares($"{m}.Moneda")} = 1 AND ISNULL({m}.Soles, 0) <= 0
                   THEN COALESCE(NULLIF({m}.MontoD, 0), {m}.MontoS, 0)
              ELSE 0 END)
        """;

    /// <summary>
    /// Importe del recibo en su moneda (lo que dice el recibo, aunque se haya pagado en soles), con la otra columna
    /// de respaldo para los registros antiguos. No es el ingreso de la caja: para sumar ingresos van las de arriba.
    /// </summary>
    public static string ReciboEnSuMoneda(string m) => $"""
        (CASE WHEN {EsDolares($"{m}.Moneda")} = 1 THEN COALESCE(NULLIF({m}.MontoD, 0), {m}.MontoS, 0)
              ELSE COALESCE(NULLIF({m}.MontoS, 0), {m}.MontoD, 0) END)
        """;
}
