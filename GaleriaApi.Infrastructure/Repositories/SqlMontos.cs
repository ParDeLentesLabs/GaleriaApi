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
}
