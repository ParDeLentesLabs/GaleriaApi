namespace GaleriaApi.Domain.Services;

/// <summary>
/// El cálculo del impuesto de arrendamiento (renta de primera categoría) tal como lo hacía
/// FoxPro, verificado contra lo que quedó grabado en <c>arren.DBF</c>:
/// <list type="bullet">
/// <item>Soles = CEILING(monto × TC) en dólares o CEILING(monto) en soles
///   (<c>arren.scx</c> Command5.Click; <c>cuadro2.scx</c> al cambiar el monto o el TC).</item>
/// <item>Tributo = CEILING(soles × % / 100).</item>
/// <item>Importe pagado = CEILING(tributo + interés) cuando se recalcula desde el monto o el TC,
///   o tributo + interés cuando se corrige a mano el tributo o el interés.</item>
/// </list>
/// FoxPro guardaba cada resultado en un campo con dos decimales antes de aplicar el CEILING
/// (<c>replace soles with monto*tc</c> y luego <c>replace all soles with ceiling(soles)</c>), así que
/// el producto se redondea a dos decimales antes de subir al sol entero.
/// </summary>
public static class CalculoImpuestoArrendamiento
{
    public const string Soles = "SOLES";
    public const string Dolares = "DOLARES";

    /// <summary>
    /// Moneda del contrato normalizada a SOLES o DOLARES. En la base conviven «Dolares»,
    /// «Dólares», «DOLARES» y «Soles»; FoxPro solo conocía «DOLARES» y «SOLES».
    /// </summary>
    public static string NormalizarMoneda(string? moneda)
    {
        var m = (moneda ?? string.Empty).Trim().ToUpperInvariant();
        return m.StartsWith("DOL", StringComparison.Ordinal) || m.StartsWith("DÓL", StringComparison.Ordinal)
               || m is "USD" or "US$" or "$" or "ME"
            ? Dolares
            : Soles;
    }

    public static bool EsDolares(string? moneda) => NormalizarMoneda(moneda) == Dolares;

    /// <summary>Base en soles enteros: el monto del contrato convertido y subido al sol siguiente.</summary>
    public static decimal BaseSoles(string? moneda, decimal monto, decimal tipoCambio)
    {
        var bruto = EsDolares(moneda) ? monto * tipoCambio : monto;
        return Math.Ceiling(Redondear2(bruto));
    }

    /// <summary>
    /// Neto e IGV de la base. La renta de primera categoría de una persona natural no lleva IGV
    /// (porcentaje 0 en Constantes, como FoxPro, que no lo conocía): entonces el neto es la base.
    /// </summary>
    public static (decimal Neto, decimal Igv) Neto(decimal baseSoles, decimal porcentajeIgv)
    {
        if (porcentajeIgv <= 0) return (baseSoles, 0m);
        var neto = Redondear2(baseSoles / (1 + porcentajeIgv / 100m));
        return (neto, baseSoles - neto);
    }

    /// <summary>Tributo resultante en soles enteros.</summary>
    public static decimal Tributo(decimal neto, decimal porcentajeRenta)
    {
        if (porcentajeRenta <= 0) return 0m;
        return Math.Ceiling(Redondear2(neto * porcentajeRenta / 100m));
    }

    /// <summary>Importe a pagar recalculado desde el monto o el TC (cuadro2.scx): sube al sol.</summary>
    public static decimal ImporteRecalculado(decimal tributo, decimal interes) =>
        Math.Ceiling(Redondear2(tributo + interes));

    /// <summary>Importe cuando se corrige a mano el tributo o el interés (cuadro2.scx): la suma.</summary>
    public static decimal ImporteManual(decimal tributo, decimal interes) => Redondear2(tributo + interes);

    /// <summary>La fila completa desde el monto del contrato, el TC y los porcentajes.</summary>
    public static ResultadoImpuesto Calcular(
        string? moneda, decimal monto, decimal tipoCambio, decimal porcentajeRenta, decimal porcentajeIgv,
        decimal interes = 0m)
    {
        var baseSoles = BaseSoles(moneda, monto, tipoCambio);
        var (neto, igv) = Neto(baseSoles, porcentajeIgv);
        var tributo = Tributo(neto, porcentajeRenta);
        return new ResultadoImpuesto(baseSoles, igv, neto, tributo, ImporteRecalculado(tributo, interes));
    }

    // Como FoxPro al guardar en un campo N(10,2): redondeo a dos decimales, mitades hacia afuera.
    private static decimal Redondear2(decimal valor) => Math.Round(valor, 2, MidpointRounding.AwayFromZero);
}

/// <summary>Resultado del cálculo de una fila: todo en soles.</summary>
public sealed record ResultadoImpuesto(decimal BaseSoles, decimal Igv, decimal Neto, decimal Tributo, decimal Importe);
