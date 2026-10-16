using GaleriaApi.Domain.Entities;
using GaleriaApi.Domain.Services;
using Xunit;

namespace GaleriaApi.Tests;

/// <summary>
/// Anular un recibo (cobro o egreso): qué se le dice a quien opera antes de hacerlo y cómo se limpia el motivo. Son reglas puras: aquí se
/// prueban sin base. Lo que la anulación hace en la base (cuotas, Situación Actual, bandera del padrón, registro de quién, cuándo y por
/// qué) se prueba de punta a punta contra la copia Galeria123 con <c>qa-123/herramientas/api/flujo_anulacion_pagos.py</c>.
/// </summary>
public sealed class AnulacionReciboTests
{
    private static readonly DateTime Hoy = new(2026, 10, 16);

    private static ResumenAnulacionRecibo Resumen(
        string op = "I",
        string grupo = "ALQUILER",
        decimal monto = 740m,
        string moneda = "SOLES",
        decimal? soles = null,
        DateTime? fecha = null,
        bool yaAnulado = false,
        DateTime? fechaAnulacion = null,
        IReadOnlyList<CuotaDeRecibo>? cuotas = null) => new()
    {
        MovimientoId = 1,
        Recibo = op == "EC" ? "EC-0003" : "CO-00070",
        Op = op,
        Tienda = "101",
        Reg = 52861,
        Grupo = grupo,
        Inquilino = "Comercial Los Andes",
        Fecha = fecha ?? Hoy,
        Monto = monto,
        Moneda = moneda,
        Soles = soles,
        Cajero = "Fredy",
        YaAnulado = yaAnulado,
        FechaAnulacion = fechaAnulacion,
        Cuotas = cuotas ?? [],
    };

    private static CuotaDeRecibo Cuota(int mes, decimal aplicado, decimal otros = 0m, decimal importe = 250m, string moneda = "SOLES")
        => new(100 + mes, mes, 2026, moneda, importe, aplicado, otros);

    private static string Todo(EvaluacionAnulacion e) => string.Join(" | ", e.Efectos);

    [Fact]
    public void ReciboYaAnulado_NoSePuedeAnularOtraVez_YDiceCuandoSeAnulo()
    {
        var e = ReglasAnulacionRecibo.Evaluar(Resumen(yaAnulado: true, fechaAnulacion: new DateTime(2026, 10, 15)), Hoy);

        Assert.False(e.PuedeAnular);
        Assert.Empty(e.Efectos);
        Assert.Single(e.Impedimentos);
        Assert.Contains("ya está anulado el 15/10/2026", e.Impedimentos[0]);
    }

    [Fact]
    public void CobroConCuotas_DiceQueCuotasVuelvenAPendienteYQueLaCajaBaja()
    {
        var e = ReglasAnulacionRecibo.Evaluar(Resumen(monto: 500m, cuotas: [Cuota(10, 250m), Cuota(11, 250m)]), Hoy);

        Assert.True(e.PuedeAnular);
        Assert.Empty(e.Impedimentos);
        var texto = Todo(e);
        Assert.Contains("CO-00070 (alquiler, S/ 500.00) queda ANULADO", texto);
        Assert.Contains("su número no se vuelve a usar", texto);
        Assert.Contains("Se deshace el pago de 2 cuotas: Oct 2026 S/ 250.00; Nov 2026 S/ 250.00", texto);
        Assert.Contains("Vuelven a la lista de Cobranza como pendientes", texto);
        Assert.Contains("La caja de hoy baja en S/ 500.00", texto);
        Assert.DoesNotContain("otro día", texto);
        Assert.Contains("Después se puede volver a cobrar: el recibo nuevo sale con otro número", texto);
    }

    [Fact]
    public void UnaCuotaConOtrosPagos_DiceCuantoConservaDeLosOtrosRecibos()
    {
        var e = ReglasAnulacionRecibo.Evaluar(Resumen(monto: 150m, cuotas: [Cuota(10, 150m, otros: 100m)]), Hoy);

        Assert.Contains("Se deshace el pago de 1 cuota: Oct 2026 S/ 150.00 (conserva S/ 100.00 pagados con otros recibos)", Todo(e));
    }

    [Fact]
    public void ReciboQueNoPagabaCuotas_DiceQueLaDeudaDelContratoVuelve()
    {
        var e = ReglasAnulacionRecibo.Evaluar(Resumen(monto: 900m), Hoy);

        Assert.Contains("no estaba aplicado a ninguna cuota", Todo(e));
        Assert.Contains("S/ 900.00 vuelven a la deuda del contrato", Todo(e));
        Assert.DoesNotContain("Se deshace el pago", Todo(e));
    }

    [Fact]
    public void ReciboMayorQueSusCuotas_AvisaQueLoQueSobraEraUnAdelanto()
    {
        var e = ReglasAnulacionRecibo.Evaluar(Resumen(monto: 300m, cuotas: [Cuota(10, 250m)]), Hoy);

        Assert.Contains("S/ 50.00 no estaban aplicados a ninguna cuota (adelanto)", Todo(e));
    }

    [Fact]
    public void ReciboDeOtroDia_AvisaYDiceLaCajaDeEseDia()
    {
        var e = ReglasAnulacionRecibo.Evaluar(Resumen(fecha: new DateTime(2026, 10, 12), cuotas: [Cuota(10, 250m)], monto: 250m), Hoy);

        var texto = Todo(e);
        Assert.Contains("La caja del 12/10/2026 baja en S/ 250.00", texto);
        Assert.Contains("Es un recibo de otro día", texto);
    }

    [Fact]
    public void ReciboEnDolaresPagadoEnSoles_LaCajaBajaEnSolesQueEntregoElInquilino()
    {
        var e = ReglasAnulacionRecibo.Evaluar(Resumen(monto: 100m, moneda: "DOLARES", soles: 350m, cuotas: [Cuota(10, 100m, importe: 500m, moneda: "DOLARES")]), Hoy);

        var texto = Todo(e);
        Assert.Contains("(alquiler, US$ 100.00)", texto);
        Assert.Contains("Oct 2026 US$ 100.00", texto);
        Assert.Contains("La caja de hoy baja en S/ 350.00", texto);
    }

    [Fact]
    public void ReciboEnDolaresPagadoEnDolares_LaCajaBajaEnDolares()
    {
        var e = ReglasAnulacionRecibo.Evaluar(Resumen(monto: 100m, moneda: "DOLARES", cuotas: [Cuota(10, 100m, importe: 500m, moneda: "DOLARES")]), Hoy);

        Assert.Contains("La caja de hoy baja en US$ 100.00", Todo(e));
    }

    [Fact]
    public void Mantenimiento_SeLlamaMantenimiento()
    {
        var e = ReglasAnulacionRecibo.Evaluar(Resumen(grupo: "MANTENIMIENTO", monto: 80m, cuotas: [Cuota(10, 80m, importe: 80m)]), Hoy);

        Assert.Contains("(mantenimiento, S/ 80.00)", Todo(e));
    }

    [Fact]
    public void EgresoDeCaja_DiceQueLaCajaSubeYNoHablaDeCuotas()
    {
        var e = ReglasAnulacionRecibo.Evaluar(Resumen(op: "EC", grupo: "EC", monto: 120m), Hoy);

        var texto = Todo(e);
        Assert.True(e.PuedeAnular);
        Assert.Contains("El egreso EC-0003 (S/ 120.00) queda ANULADO", texto);
        Assert.Contains("La caja de hoy sube en S/ 120.00", texto);
        Assert.DoesNotContain("cuota", texto);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("    ")]
    public void MotivoVacio_SeAceptaYQuedaSinMotivo(string? motivo)
    {
        Assert.Null(ReglasAnulacionRecibo.NormalizarMotivo(motivo));
    }

    [Fact]
    public void Motivo_SeLimpiaDeEspaciosDeMas()
    {
        Assert.Equal("Cobro duplicado", ReglasAnulacionRecibo.NormalizarMotivo("   Cobro duplicado \n"));
    }

    [Fact]
    public void MotivoDeMasDelMaximo_SeRechazaConUnMensajeClaro()
    {
        var ok = new string('a', ReglasAnulacionRecibo.MotivoMaximo);
        Assert.Equal(ok, ReglasAnulacionRecibo.NormalizarMotivo(ok));

        var error = Assert.Throws<ArgumentException>(() => ReglasAnulacionRecibo.NormalizarMotivo(ok + "b"));
        Assert.Contains("400", error.Message);
    }

    [Theory]
    [InlineData(1, 2026, "Ene 2026")]
    [InlineData(9, 2026, "Set 2026")]
    [InlineData(12, 2027, "Dic 2027")]
    public void EtiquetaDelPeriodo_EsElMesCortoYElAnno(int mes, int anno, string esperado)
    {
        Assert.Equal(esperado, ReglasAnulacionRecibo.EtiquetaPeriodo(mes, anno));
    }

    [Theory]
    [InlineData(1, 2026, "ENERO 2026")]
    [InlineData(9, 2026, "SETIEMBRE 2026")]
    [InlineData(12, 2027, "DICIEMBRE 2027")]
    [InlineData(13, 2026, "13/2026")]
    public void EtiquetaDelMesCompleto_EsComoSalenLosPeriodosEnLosRecibos(int mes, int anno, string esperado)
    {
        Assert.Equal(esperado, ReglasAnulacionRecibo.EtiquetaMesCompleto(mes, anno));
    }
}
