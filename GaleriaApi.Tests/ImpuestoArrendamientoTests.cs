using System.Globalization;
using GaleriaApi.Domain.Services;
using Xunit;

namespace GaleriaApi.Tests;

/// <summary>
/// El cálculo del impuesto de arrendamiento contra lo que grabó FoxPro en arren.DBF
/// (Datos/arren_foxpro.csv: solo las cifras de 945 filas, 01/2018-04/2019).
/// </summary>
public class ImpuestoArrendamientoTests
{
    private sealed record FilaFoxPro(
        string Periodo, string Moneda, decimal Monto, decimal TipoCambio, decimal Porcentaje,
        decimal Soles, decimal Impuesto, decimal Interes, decimal Importe);

    private static decimal D(string s) => decimal.Parse(s, NumberStyles.Number, CultureInfo.InvariantCulture);

    private static readonly Lazy<IReadOnlyList<FilaFoxPro>> FoxPro = new(() =>
    {
        var ruta = Path.Combine(AppContext.BaseDirectory, "Datos", "arren_foxpro.csv");
        return File.ReadAllLines(ruta)
            .Where(l => l.Length > 0 && !l.StartsWith('#'))
            .Select(l => l.Split(';'))
            .Select(c => new FilaFoxPro(c[0], c[1], D(c[2]), D(c[3]), D(c[4]), D(c[5]), D(c[6]), D(c[7]), D(c[8])))
            .ToList();
    });

    [Fact]
    public void El_archivo_de_FoxPro_trae_todas_las_filas()
    {
        Assert.Equal(945, FoxPro.Value.Count);
    }

    [Fact]
    public void La_base_en_soles_cuadra_al_centimo_con_FoxPro()
    {
        // FoxPro solo calculaba la base si la moneda era DOLARES o SOLES (arren.scx: «replace soles
        // with monto*tc for moneda="DOLARES"» y «... with monto for moneda="SOLES"»).
        var filas = FoxPro.Value.Where(f => f.Moneda is "DOLARES" or "SOLES").ToList();
        var noCuadran = filas
            .Where(f => CalculoImpuestoArrendamiento.BaseSoles(f.Moneda, f.Monto, f.TipoCambio) != f.Soles)
            .ToList();

        Assert.Equal(806, filas.Count);
        Assert.Equal(804, filas.Count - noCuadran.Count);

        // Las dos que no salen son del período 12/2018, que quedó dañado en FoxPro (en casi todas
        // sus filas la moneda tiene números): 280 dólares con TC 3.37 grabados como 280 soles, y
        // 170 soles con TC 8 grabados como 1 sol.
        Assert.Collection(noCuadran.OrderBy(f => f.Moneda),
            f => Assert.Equal(("12/2018", "DOLARES", 280m, 280m), (f.Periodo, f.Moneda, f.Monto, f.Soles)),
            f => Assert.Equal(("12/2018", "SOLES", 170m, 1m), (f.Periodo, f.Moneda, f.Monto, f.Soles)));
    }

    [Fact]
    public void El_tributo_cuadra_al_centimo_con_FoxPro()
    {
        var filas = FoxPro.Value.Where(f => f.Porcentaje > 0).ToList();

        Assert.Equal(935, filas.Count);
        Assert.All(filas, f => Assert.Equal(f.Impuesto, CalculoImpuestoArrendamiento.Tributo(f.Soles, f.Porcentaje)));
    }

    [Fact]
    public void El_importe_pagado_sale_con_las_reglas_de_cuadro2()
    {
        // Al cambiar el monto o el TC: CEILING(tributo + interés). Al corregir a mano el tributo
        // o el interés: la suma. 52 filas salen por la primera regla y 1 por la segunda.
        var filas = FoxPro.Value.Where(f => f.Importe > 0).ToList();

        Assert.Equal(53, filas.Count);
        Assert.All(filas, f => Assert.True(
            f.Importe == CalculoImpuestoArrendamiento.ImporteRecalculado(f.Impuesto, f.Interes)
            || f.Importe == CalculoImpuestoArrendamiento.ImporteManual(f.Impuesto, f.Interes),
            $"{f.Periodo}: tributo {f.Impuesto} + interés {f.Interes} ≠ {f.Importe}"));
        Assert.Equal(52, filas.Count(f => f.Importe == CalculoImpuestoArrendamiento.ImporteRecalculado(f.Impuesto, f.Interes)));
    }

    [Theory]
    [InlineData("DOLARES", "170", "3.37", "573")]   // 572.90 sube a 573
    [InlineData("DOLARES", "1000", "3.37", "3370")] // exacto: no sube
    [InlineData("Dólares", "280", "3.37", "944")]   // 943.60
    [InlineData("SOLES", "100.30", "3.37", "101")]  // en soles no se convierte, pero sube al sol
    [InlineData("Soles", "450", "3.37", "450")]
    [InlineData(null, "380", "3.37", "380")]        // sin moneda: soles
    public void La_base_sube_al_sol_entero(string? moneda, string monto, string tc, string esperado)
    {
        Assert.Equal(D(esperado), CalculoImpuestoArrendamiento.BaseSoles(moneda, D(monto), D(tc)));
    }

    [Fact]
    public void El_producto_se_redondea_a_dos_decimales_antes_de_subir_como_en_FoxPro()
    {
        // 1001 × 3.001 = 3004.001: FoxPro lo guardaba en un campo de dos decimales (3004.00) y el
        // CEILING daba 3004, no 3005.
        Assert.Equal(3004m, CalculoImpuestoArrendamiento.BaseSoles("DOLARES", 1001m, 3.001m));
    }

    [Theory]
    [InlineData("573", "5", "0", "29")]      // 28.65 sube a 29
    [InlineData("944", "5", "0", "48")]      // 47.20
    [InlineData("1000", "5", "0", "50")]     // exacto
    [InlineData("1180", "5", "18", "50")]    // con IGV: neto 1000
    [InlineData("1000", "0", "0", "0")]      // sin porcentaje de renta no hay tributo
    public void El_tributo_sube_al_sol_entero(string baseSoles, string renta, string igv, string esperado)
    {
        var (neto, _) = CalculoImpuestoArrendamiento.Neto(D(baseSoles), D(igv));
        Assert.Equal(D(esperado), CalculoImpuestoArrendamiento.Tributo(neto, D(renta)));
    }

    [Fact]
    public void Sin_IGV_el_neto_es_la_base_como_en_FoxPro()
    {
        var r = CalculoImpuestoArrendamiento.Calcular("DOLARES", 170m, 3.37m, 5m, 0m);
        Assert.Equal(new ResultadoImpuesto(573m, 0m, 573m, 29m, 29m), r);
    }

    [Fact]
    public void El_importe_recalculado_sube_al_sol_y_el_manual_es_la_suma()
    {
        Assert.Equal(24m, CalculoImpuestoArrendamiento.ImporteRecalculado(12.20m, 11m));
        Assert.Equal(23.20m, CalculoImpuestoArrendamiento.ImporteManual(12.20m, 11m));
        Assert.Equal(29m, CalculoImpuestoArrendamiento.ImporteRecalculado(29m, 0m));
    }

    [Theory]
    [InlineData("DOLARES", "DOLARES")]
    [InlineData("Dolares", "DOLARES")]
    [InlineData("Dólares", "DOLARES")]
    [InlineData("USD", "DOLARES")]
    [InlineData("SOLES", "SOLES")]
    [InlineData("Soles", "SOLES")]
    [InlineData("", "SOLES")]
    [InlineData(null, "SOLES")]
    public void La_moneda_se_normaliza(string? moneda, string esperada)
    {
        Assert.Equal(esperada, CalculoImpuestoArrendamiento.NormalizarMoneda(moneda));
    }
}
