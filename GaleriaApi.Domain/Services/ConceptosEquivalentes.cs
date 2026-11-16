namespace GaleriaApi.Domain.Services;

/// <summary>
/// Códigos distintos que son el mismo cargo, para no generarlo dos veces en el mes ni perder el mes
/// anterior al copiarlo. El mantenimiento se genera con E006, como FoxPro (14.007 cargos en
/// cta_cte.dbf, y el cobro ya graba E006); antes la web lo generaba con VA002, que en PLAN_5 es un
/// concepto de egreso. La energía se generaba con LUZ antes de E004.
/// </summary>
public static class ConceptosEquivalentes
{
    private static readonly string[][] Grupos =
    [
        ["E006", "VA002"],
        ["E004", "LUZ"],
    ];

    /// <summary>El código y después sus equivalentes, en mayúsculas y sin repetir.</summary>
    public static IReadOnlyList<string> Con(string? codigo)
    {
        var cod = (codigo ?? string.Empty).Trim().ToUpperInvariant();
        if (cod.Length == 0) return [];

        var grupo = Grupos.FirstOrDefault(g => g.Contains(cod));
        return grupo is null ? [cod] : [cod, .. grupo.Where(c => c != cod)];
    }

    /// <summary>
    /// El código con el que se agrupan los equivalentes: E006 para VA002 y E004 para LUZ. Así el
    /// cuadro del mes suma en una sola columna el mantenimiento generado con uno u otro código.
    /// </summary>
    public static string Canonico(string? codigo)
    {
        var cod = (codigo ?? string.Empty).Trim().ToUpperInvariant();
        return Grupos.FirstOrDefault(g => g.Contains(cod))?[0] ?? cod;
    }
}
