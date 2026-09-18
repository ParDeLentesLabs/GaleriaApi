using GaleriaApi.Domain.Entities;
using GaleriaApi.Domain.Services;
using Xunit;

namespace GaleriaApi.Tests;

/// <summary>
/// Reglas de Comprobantes → deudas: qué conceptos admite Deudas Varias y qué cuotas de alquiler
/// se pueden corregir o borrar sin descuadrar lo ya cobrado.
/// </summary>
public class DeudasTests
{
    [Theory]
    [InlineData("E005", "MANTENIMIENTO", "E")]
    [InlineData(" e007 ", " mantenimiento ", " e ")]
    public void DeudasVarias_ConceptoDeCobroDelMantenimiento_SeAdmite(string codigo, string grupo, string tc)
    {
        Assert.Null(ConceptosDeudasVarias.MotivoExclusion(codigo, grupo, tc, activo: true));
    }

    [Theory]
    [InlineData("E001", "ALQUILER", "E", "Deuda de Alquiler")]
    [InlineData("AR", "ALQUILER", "E", "Deuda de Alquiler")]
    [InlineData("E003", "MANTENIMIENTO", "E", "arbitrios")]
    [InlineData("E004", "MANTENIMIENTO", "E", "Energía")]
    [InlineData("E002", "MANTENIMIENTO", "E", "Deuda Agua")]
    [InlineData("E006", "MANTENIMIENTO", "E", "Gastos de Mantenimiento")]
    [InlineData("VA002", "MANTENIMIENTO", "S", "egreso")]
    [InlineData("E009", "OTROS", "E", "MANTENIMIENTO")]
    public void DeudasVarias_ConceptoConPantallaPropiaOEgreso_SeExcluyeConSuMotivo(
        string codigo, string grupo, string tc, string motivoContiene)
    {
        var motivo = ConceptosDeudasVarias.MotivoExclusion(codigo, grupo, tc, activo: true);

        Assert.NotNull(motivo);
        Assert.Contains(motivoContiene, motivo, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void DeudasVarias_ConceptoInactivo_SeExcluye()
    {
        Assert.Equal("Está inactivo.", ConceptosDeudasVarias.MotivoExclusion("E005", "MANTENIMIENTO", "E", activo: false));
    }

    [Theory]
    [InlineData("E006", "E006,VA002")]
    [InlineData(" va002 ", "VA002,E006")]
    [InlineData("LUZ", "LUZ,E004")]
    [InlineData("QAV01", "QAV01")]
    [InlineData("", "")]
    public void ConceptosEquivalentes_DevuelveElCodigoYDespuesSusEquivalentes(string codigo, string esperado)
    {
        // El mantenimiento generado con VA002 cuenta como el de E006: no se cobra dos veces el mes.
        Assert.Equal(esperado, string.Join(",", ConceptosEquivalentes.Con(codigo)));
    }

    [Fact]
    public void CuotaAlquiler_SinCobrosNiDescuento_EsPendienteYModificable()
    {
        var cuota = new CuotaAlquiler { Importe = 1800m };

        Assert.Equal("PENDIENTE", cuota.EstadoCobro);
        Assert.True(cuota.Modificable);
    }

    [Fact]
    public void CuotaAlquiler_ConPagoACuenta_NoSeModifica()
    {
        var cuota = new CuotaAlquiler { Importe = 1800m, Pagado = 500m };

        Assert.Equal("A_CUENTA", cuota.EstadoCobro);
        Assert.False(cuota.Modificable);
    }

    [Fact]
    public void CuotaAlquiler_ConDescuento_NoSeModifica()
    {
        var cuota = new CuotaAlquiler { Importe = 1800m, Descontado = 120m };

        Assert.Equal("CON_DESCUENTO", cuota.EstadoCobro);
        Assert.False(cuota.Modificable);
    }

    [Theory]
    [InlineData(true, null)]
    [InlineData(false, "B001-00012")]
    public void CuotaAlquiler_Cancelada_EsCobradaYNoSeModifica(bool cancelada, string? recibo)
    {
        var cuota = new CuotaAlquiler { Importe = 1800m, Cancelada = cancelada, Recibo = recibo };

        Assert.Equal("COBRADA", cuota.EstadoCobro);
        Assert.False(cuota.Modificable);
    }
}
