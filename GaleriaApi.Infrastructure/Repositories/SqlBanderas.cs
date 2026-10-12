namespace GaleriaApi.Infrastructure.Repositories;

/// <summary>
/// Las marcas «Alquileres» y «Mantenimiento» del padrón (<c>CancelaAlquiler</c> y <c>CancelaMantenimiento</c>: PENDIENTE o
/// CANCELADO) calculadas desde las cuotas con la misma regla que Cobranza (B-53 del CODIGO 123; CO-7 de las brechas de FoxPro).
/// <para>
/// Las columnas guardadas dependían de que cada operación se acordara de reescribirlas (cobrar, anular un recibo, generar o
/// borrar cuotas, descontar, ampliar, renovar…) y varias no lo hacían: Ver Padrón decía «Alquileres: Pendiente» de un contrato
/// pagado entero y «Mantenimiento: Cancelado» de uno con cuotas por cobrar. FoxPro las recalculaba cada vez que se consultaba la
/// tienda; aquí se calculan al leer, y los datos viejos se corrigen solos, sin tocarlos:
/// </para>
/// <list type="bullet">
///   <item>PENDIENTE si el contrato tiene cuotas del concepto con saldo, que son las que Cobranza ofrece para cobrar
///   (<c>CobranzaRepository.ObtenerDeudasPendientesAsync</c>): <c>Op = 'I'</c>, sin recibo y sin cancelar, del mismo Reg.
///   Una cuota con un pago parcial sigue sin recibo y sin cancelar: sigue con saldo.</item>
///   <item>CANCELADO si tiene cuotas del concepto (<c>Serie IS NULL</c> y <c>Mes IS NOT NULL</c>, como en el estado de cuenta)
///   y ninguna con saldo.</item>
///   <item>Sin cuotas del concepto no hay nada que calcular y vale la marca guardada: contratos heredados de FoxPro que se
///   cobran sin cuotas y contratos nuevos a los que todavía no se les generó deuda.</item>
/// </list>
/// Las operaciones que ya reescriben la columna (cobrar, generar cuotas, borrarlas, ampliar, renovar) siguen haciéndolo: la
/// marca guardada es la que vale solo cuando el contrato no tiene cuotas.
/// <para>
/// La regla se escribe una vez y sale en dos formas, porque la que conviene depende de cuántos contratos se leen (medido con 700
/// contratos y 92 000 movimientos, el tamaño de una galería a los tres años):
/// </para>
/// <list type="bullet">
///   <item><see cref="Alquiler"/> y <see cref="Mantenimiento"/>: un escalar entre paréntesis que mira las cuotas del contrato de
///   cada fila. Se evalúa solo para las filas que salen (una página de la grilla, una tienda, un DNI): 60–80 ms para 200 filas.
///   Para toda la lista costaba 550–700 ms.</item>
///   <item><see cref="Resumen"/> con <see cref="AlquilerDe"/> y <see cref="MantenimientoDe"/>: un <c>LEFT JOIN</c> a un resumen
///   de las cuotas por contrato que recorre <c>Movimiento</c> una sola vez. Para listados completos (padrón, Situación Actual,
///   reporte de deudas): 140–170 ms para los 700 contratos, y con una sola tienda o un solo Reg el optimizador empuja el filtro
///   al resumen (menos de 10 ms).</item>
/// </list>
/// Ninguna lleva parámetros; <c>p</c> es el alias de <c>dbo.Padron</c> (o de su vista <c>dbo.PadronActivo</c>).
/// </summary>
internal static class SqlBanderas
{
    // ── La regla, una sola vez ────────────────────────────────────────────────────────────────────

    /// <summary>La cuota (alias <paramref name="m"/>) es del concepto: el grupo sin espacios ni mayúsculas, como en el resto de los reportes.</summary>
    private static string DelConcepto(string m, string grupo) => $"UPPER(LTRIM(RTRIM(ISNULL({m}.Grupo, '')))) = '{grupo}'";

    /// <summary>La cuota tiene saldo: es lo que Cobranza ofrece para cobrar (<c>ObtenerDeudasPendientesAsync</c>).</summary>
    private static string ConSaldo(string m) => $"{m}.Op = 'I' AND {m}.Recibo IS NULL AND ISNULL({m}.Estado, 0) = 0";

    /// <summary>Es una cuota (pagada o no) y no un recibo: así la reconoce el estado de cuenta.</summary>
    private static string EsCuota(string m) => $"{m}.Op = 'I' AND {m}.Serie IS NULL AND {m}.Mes IS NOT NULL";

    // ── Forma 1: un escalar por fila ──────────────────────────────────────────────────────────────

    /// <summary>Marca «Alquileres» del contrato (alias <paramref name="p"/>): PENDIENTE, CANCELADO o la guardada si no tiene cuotas.</summary>
    /// <param name="sinBloqueo">Lee las cuotas con <c>NOLOCK</c>, como las demás tablas de la grilla del padrón.</param>
    public static string Alquiler(string p, bool sinBloqueo = false) =>
        Escalar(p, "ALQUILER", "CancelaAlquiler", sinBloqueo);

    /// <summary>Marca «Mantenimiento» del contrato (alias <paramref name="p"/>): PENDIENTE, CANCELADO o la guardada si no tiene cuotas.</summary>
    /// <param name="sinBloqueo">Lee las cuotas con <c>NOLOCK</c>, como las demás tablas de la grilla del padrón.</param>
    public static string Mantenimiento(string p, bool sinBloqueo = false) =>
        Escalar(p, "MANTENIMIENTO", "CancelaMantenimiento", sinBloqueo);

    private static string Escalar(string p, string grupo, string columna, bool sinBloqueo)
    {
        var hint = sinBloqueo ? " WITH (NOLOCK)" : string.Empty;

        return $"""
            (CASE WHEN EXISTS (
                      SELECT 1 FROM dbo.Movimiento bq{hint}
                      WHERE bq.EmpresaId = {p}.EmpresaId
                        AND bq.Reg       = {p}.Reg
                        AND bq.Codigo    = LTRIM(RTRIM({p}.Puesto))
                        AND {DelConcepto("bq", grupo)}
                        AND {ConSaldo("bq")})
                  THEN 'PENDIENTE'
                  WHEN EXISTS (
                      SELECT 1 FROM dbo.Movimiento bc{hint}
                      WHERE bc.EmpresaId = {p}.EmpresaId
                        AND bc.Reg       = {p}.Reg
                        AND bc.Codigo    = LTRIM(RTRIM({p}.Puesto))
                        AND {DelConcepto("bc", grupo)}
                        AND {EsCuota("bc")})
                  THEN 'CANCELADO'
                  ELSE {p}.{columna} END)
            """;
    }

    // ── Forma 2: un resumen de las cuotas por contrato, unido a la lista ─────────────────────────

    /// <summary>
    /// <c>LEFT JOIN</c> al resumen de cuotas por contrato (alias <paramref name="r"/>); va en el FROM junto a la tabla
    /// <paramref name="p"/>. Después, <see cref="AlquilerDe"/> y <see cref="MantenimientoDe"/> dan las marcas. El resumen agrupa por
    /// el código sin espacios, así que cada contrato une con una sola fila aunque un código viejo traiga espacios.
    /// </summary>
    public static string Resumen(string p, string r, bool sinBloqueo = false)
    {
        var hint = sinBloqueo ? " WITH (NOLOCK)" : string.Empty;

        string Columna(string grupo, string nombre, string condicion) =>
            $"MAX(CASE WHEN {DelConcepto("m", grupo)} AND {condicion} THEN 1 ELSE 0 END) AS {nombre}";

        return $"""
            LEFT JOIN (
                SELECT m.EmpresaId, m.Reg, LTRIM(RTRIM(m.Codigo)) AS Codigo,
                       {Columna("ALQUILER", "AlqConSaldo", ConSaldo("m"))},
                       {Columna("ALQUILER", "AlqCuotas", EsCuota("m"))},
                       {Columna("MANTENIMIENTO", "MantConSaldo", ConSaldo("m"))},
                       {Columna("MANTENIMIENTO", "MantCuotas", EsCuota("m"))}
                FROM dbo.Movimiento m{hint}
                WHERE m.Op = 'I' AND m.Reg IS NOT NULL
                GROUP BY m.EmpresaId, m.Reg, LTRIM(RTRIM(m.Codigo))) {r}
              ON {r}.EmpresaId = {p}.EmpresaId AND {r}.Reg = {p}.Reg AND {r}.Codigo = LTRIM(RTRIM({p}.Puesto))
            """;
    }

    /// <summary>Marca «Alquileres» con el resumen <paramref name="r"/> unido por <see cref="Resumen"/>.</summary>
    public static string AlquilerDe(string p, string r) =>
        $"(CASE WHEN {r}.AlqConSaldo = 1 THEN 'PENDIENTE' WHEN {r}.AlqCuotas = 1 THEN 'CANCELADO' ELSE {p}.CancelaAlquiler END)";

    /// <summary>Marca «Mantenimiento» con el resumen <paramref name="r"/> unido por <see cref="Resumen"/>.</summary>
    public static string MantenimientoDe(string p, string r) =>
        $"(CASE WHEN {r}.MantConSaldo = 1 THEN 'PENDIENTE' WHEN {r}.MantCuotas = 1 THEN 'CANCELADO' ELSE {p}.CancelaMantenimiento END)";
}
