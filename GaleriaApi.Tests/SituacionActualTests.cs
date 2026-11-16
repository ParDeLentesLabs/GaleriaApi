using GaleriaApi.Domain.Services;
using Xunit;

namespace GaleriaApi.Tests;

/// <summary>
/// Situación Actual calculada: con cuotas (decisión del 18/09/2026) y, sin cuotas, como FoxPro
/// (padron.Form1.Init), además del cuadro de Recibos de Mantenimiento y las cartas del memorándum.
/// </summary>
public class SituacionActualTests
{
    private static readonly DateTime Hoy = new(2026, 9, 19);

    private static CuotaSituacion Cuota(int mes, int anno, decimal importe, decimal pagado = 0m, bool cancelada = false, int dia = 1)
    {
        var desde = new DateTime(anno, mes, dia);
        return new CuotaSituacion(mes, anno, desde, desde, desde.AddMonths(1), importe, pagado, cancelada);
    }

    private static readonly ContratoSituacion Seis = new(new DateTime(2026, 7, 1), new DateTime(2027, 1, 1), 6, 500m);

    [Fact]
    public void ConCuotas_SinPagos_R3EsLoVencidoIncluidoElMesQueCorre()
    {
        // Julio, agosto y setiembre ya empezaron (se paga adelantado); octubre en adelante no.
        var cuotas = Enumerable.Range(7, 6).Select(mes => Cuota(mes, 2026, 500m)).ToList();

        var r = SituacionActualCalculo.Calcular(Seis, cuotas, pagosContrato: 0m, Hoy);

        Assert.Equal(SituacionActualCalculo.OrigenCuotas, r.Origen);
        Assert.Equal(3000m, r.Total);
        Assert.Equal(0m, r.ACuenta);
        Assert.Equal(3000m, r.Saldo);
        Assert.Equal(SituacionActualCalculo.Saldo, r.Estado);
        Assert.Equal(0m, r.R1);
        Assert.Equal(6m, r.R2);
        Assert.Equal(3m, r.R3);
        Assert.Equal(1500m, r.SaldoVencido);
        Assert.Equal(3, r.CuotasVencidas);
        Assert.Equal(new DateTime(2026, 7, 1), r.ProximoVencimiento);
        Assert.Equal(9, r.Periodo);
        Assert.Equal(new DateTime(2026, 10, 1), r.Vencimiento);
    }

    [Fact]
    public void ConCuotas_PagoParcial_CuentaLaParteQueFalta()
    {
        var cuotas = new List<CuotaSituacion>
        {
            Cuota(7, 2026, 500m, cancelada: true, pagado: 500m),
            Cuota(8, 2026, 500m, pagado: 200m),
            Cuota(9, 2026, 500m),
            Cuota(10, 2026, 500m),
        };

        var r = SituacionActualCalculo.Calcular(Seis, cuotas, 0m, Hoy);

        Assert.Equal(700m, r.ACuenta);
        Assert.Equal(1300m, r.Saldo);
        Assert.Equal(1.4m, r.R1);
        Assert.Equal(2.6m, r.R2);
        // Agosto debe 300 (0,6 de mes) y setiembre 500 (1 mes).
        Assert.Equal(1.6m, r.R3);
        Assert.Equal(800m, r.SaldoVencido);
        Assert.Equal(new DateTime(2026, 8, 1), r.ProximoVencimiento);
    }

    [Fact]
    public void ConCuotas_ElDiaQueEmpiezaLaCuotaTodaviaNoEstaVencida()
    {
        var cuotas = new List<CuotaSituacion> { Cuota(9, 2026, 500m, dia: 19), Cuota(10, 2026, 500m, dia: 19) };

        var r = SituacionActualCalculo.Calcular(Seis, cuotas, 0m, Hoy);

        Assert.Equal(0m, r.R3);
        Assert.Equal(0m, r.SaldoVencido);
        Assert.Equal(SituacionActualCalculo.Saldo, r.Estado);
    }

    [Fact]
    public void ConCuotas_TodoPagado_QuedaCanceladoConR3EnCero()
    {
        var cuotas = new List<CuotaSituacion>
        {
            Cuota(7, 2026, 500m, pagado: 500m, cancelada: true),
            Cuota(8, 2026, 500m, pagado: 500m, cancelada: true),
        };

        var r = SituacionActualCalculo.Calcular(Seis, cuotas, 0m, Hoy);

        Assert.Equal(SituacionActualCalculo.Cancelado, r.Estado);
        Assert.Equal(0m, r.Saldo);
        Assert.Equal(2m, r.R1);
        Assert.Equal(0m, r.R3);
        Assert.Null(r.ProximoVencimiento);
    }

    [Fact]
    public void SinCuotas_ComoFoxPro_MesesPorMensualMenosPagos()
    {
        var r = SituacionActualCalculo.Calcular(Seis, [], pagosContrato: 1000m, Hoy);

        Assert.Equal(SituacionActualCalculo.OrigenContrato, r.Origen);
        Assert.Equal(3000m, r.Total);
        Assert.Equal(1000m, r.ACuenta);
        Assert.Equal(2000m, r.Saldo);
        Assert.Equal(2m, r.R1);
        Assert.Equal(4m, r.R2);
        // Tres meses empezados (julio, agosto, setiembre) menos dos pagados.
        Assert.Equal(1m, r.R3);
        Assert.Equal(500m, r.SaldoVencido);
        Assert.Equal(new DateTime(2026, 9, 1), r.ProximoVencimiento);
        Assert.Equal(new DateTime(2026, 10, 1), r.Vencimiento);
    }

    [Fact]
    public void SinCuotas_ContratoTerminado_R3NoPasaDelPlazo()
    {
        var viejo = new ContratoSituacion(new DateTime(2023, 1, 1), new DateTime(2024, 1, 1), 12, 100m);

        var r = SituacionActualCalculo.Calcular(viejo, [], pagosContrato: 600m, Hoy);

        // FoxPro seguía contando meses después del fin: R3 = 45 − 6 y cobraba 3,900 de un saldo de 600.
        Assert.Equal(6m, r.R3);
        Assert.Equal(600m, r.SaldoVencido);
        Assert.Equal(new DateTime(2024, 1, 1), r.Vencimiento);
    }

    [Fact]
    public void SinCuotas_PagadoDeMas_QuedaCanceladoConElSaldoNegativo()
    {
        var r = SituacionActualCalculo.Calcular(Seis, [], pagosContrato: 3100m, Hoy);

        Assert.Equal(SituacionActualCalculo.Cancelado, r.Estado);
        Assert.Equal(-100m, r.Saldo);
        Assert.Equal(0m, r.R3);
        Assert.Equal(0m, r.SaldoVencido);
    }

    [Theory]
    [InlineData("2026-07-01", 6, "2026-09-19", 3)]
    [InlineData("2026-09-19", 6, "2026-09-19", 0)]
    [InlineData("2026-09-18", 6, "2026-09-19", 1)]
    [InlineData("2020-01-01", 12, "2026-09-19", 12)]
    public void MesesEmpezados_CuentaLosPeriodosQueYaEmpezaron(string inicio, int meses, string hoy, int esperado)
    {
        Assert.Equal(esperado, SituacionActualCalculo.MesesEmpezados(DateTime.Parse(inicio), meses, DateTime.Parse(hoy)));
    }

    // ── Cuadro de Recibos de Mantenimiento ─────────────────────────────────────

    [Fact]
    public void Cuadro_CuotaConSuLineaDeCtaCte_UsaLosPagosYElDescuentoDeLaCuota()
    {
        var cargos = new List<CargoMantenimiento>
        {
            new(1, "VA002", "MANTENIMIENTO", 8, 2026, 100m, new DateTime(2026, 9, 5), new DateTime(2026, 8, 28)),
            new(2, "VA002", "MANTENIMIENTO", 9, 2026, 100m, new DateTime(2026, 10, 5), new DateTime(2026, 9, 28)),
            new(3, "LUZ", "ENERGIA ELECTRICA", 9, 2026, 40m, new DateTime(2026, 10, 5), new DateTime(2026, 9, 28)),
        };
        var cuotas = new List<CuotaMantenimiento>
        {
            new(11, "MANTENIMIENTO", 8, 2026, 100m, 0m, 60m, false, new DateTime(2026, 9, 5)),
            new(12, "MANTENIMIENTO", 9, 2026, 80m, 20m, 0m, false, new DateTime(2026, 10, 5)),
            new(13, "ENERGIA ELECTRICA", 9, 2026, 40m, 0m, 40m, true, new DateTime(2026, 10, 5)),
        };

        var conciliados = CuadroMantenimiento.Conciliar(cargos, cuotas, pagosSinAplicar: 0m);
        var fila = CuadroMantenimiento.Fila(conciliados, 9, 2026);

        Assert.Equal(100m, fila.Montos["E006"]);
        Assert.Equal(40m, fila.Montos["E004"]);
        Assert.Equal(140m, fila.TotalMes);
        Assert.Equal(100m, fila.CargosAnteriores);
        Assert.Equal(240m, fila.TotalDeuda);
        Assert.Equal(100m, fila.Cobrado);
        Assert.Equal(20m, fila.Descuento);
        Assert.Equal(40m, fila.SaldoAnterior);
        Assert.Equal(80m, fila.SaldoMes);
        Assert.Equal(120m, fila.PorCobrar);
        Assert.Equal(fila.TotalDeuda, fila.Cobrado + fila.Descuento + fila.PorCobrar);
        Assert.Equal(new DateTime(2026, 10, 5), fila.UltimoDiaPago);
        Assert.Equal(new DateTime(2026, 9, 28), fila.LecturaHasta);
        Assert.True(fila.TieneCargoMes);
    }

    [Fact]
    public void Cuadro_CargosHeredadosSinCuota_LosCubreLoCobradoSinAplicarDelMasAntiguo()
    {
        var cargos = new List<CargoMantenimiento>
        {
            new(1, "E006", "MANTENIMIENTO", 7, 2026, 100m, null, null),
            new(2, "E006", "MANTENIMIENTO", 8, 2026, 100m, null, null),
            new(3, "E006", "MANTENIMIENTO", 9, 2026, 100m, null, null),
        };

        var fila = CuadroMantenimiento.Fila(CuadroMantenimiento.Conciliar(cargos, [], pagosSinAplicar: 150m), 9, 2026);

        Assert.Equal(100m, fila.TotalMes);
        Assert.Equal(200m, fila.CargosAnteriores);
        Assert.Equal(150m, fila.Cobrado);
        Assert.Equal(50m, fila.SaldoAnterior);
        Assert.Equal(150m, fila.PorCobrar);
    }

    [Fact]
    public void Cuadro_LosCargosDeMesesPosterioresNoCuentan()
    {
        var cuotas = new List<CuotaMantenimiento>
        {
            new(1, "MANTENIMIENTO", 9, 2026, 100m, 0m, 0m, false, null),
            new(2, "MANTENIMIENTO", 10, 2026, 100m, 0m, 0m, false, null),
        };

        var fila = CuadroMantenimiento.Fila(CuadroMantenimiento.Conciliar([], cuotas, 0m), 9, 2026);

        Assert.Equal(100m, fila.TotalDeuda);
        Assert.Equal(100m, fila.PorCobrar);
    }

    [Fact]
    public void Cuadro_CuotaSinLineaDeCtaCte_TomaElCodigoPorElNombre()
    {
        var cuotas = new List<CuotaMantenimiento> { new(1, "Mantenimiento", 9, 2026, 100m, 0m, 0m, false, null) };

        var conciliados = CuadroMantenimiento.Conciliar([], cuotas, 0m, nombre => nombre?.ToUpperInvariant() == "MANTENIMIENTO" ? "VA002" : null);

        Assert.Equal("E006", Assert.Single(conciliados).Clave);
    }

    // ── Cartas del memorándum ──────────────────────────────────────────────────

    private static ContratoMemo Memo(string clave, string tienda, int reg, decimal r3, decimal vencido, string estado = "SALDO", string moneda = "SOLES") =>
        new(clave, "Cliente " + clave, tienda, reg, null, new DateTime(2026, 1, 1).AddMonths(reg % 12), null, moneda,
            1000m, 0m, vencido + 100m, vencido, r3, estado);

    [Fact]
    public void Memo_UnaCartaPorInquilinoConSusContratosDelRango()
    {
        var contratos = new List<ContratoMemo>
        {
            Memo("D:1", "101", 1, 2m, 1000m),
            Memo("D:1", "102", 2, 3m, 1500m),
            Memo("D:2", "201", 3, 0.5m, 250m),
            Memo("D:3", "301", 4, 4m, 0m, estado: "CANCELADO"),
        };

        var cartas = MemorandumCartas.Alquiler(contratos, r3Desde: 1m, r3Hasta: 99m, agruparTienda: false);

        var carta = Assert.Single(cartas);
        Assert.Equal("D:1", carta.Clave);
        Assert.Equal(2, carta.Lineas.Count);
        Assert.Equal(2500m, carta.TotalSoles);
        Assert.Equal(new[] { "101", "102" }, carta.Tiendas);
    }

    [Fact]
    public void Memo_AgrupandoEntranLosDemasContratosConSaldoDeLaTienda()
    {
        var contratos = new List<ContratoMemo>
        {
            Memo("D:1", "101", 1, 5m, 900m),
            // El contrato renovado de la misma tienda con R3 fuera del rango.
            Memo("D:1", "101", 2, 0.5m, 250m),
            Memo("D:1", "102", 3, 0.5m, 100m),
        };

        var cartas = MemorandumCartas.Alquiler(contratos, 1m, 99m, agruparTienda: true);

        var carta = Assert.Single(cartas);
        Assert.Equal(2, carta.Lineas.Count);
        Assert.Equal(1150m, carta.TotalSoles);
    }

    [Fact]
    public void Memo_SeparaSolesYDolaresYOmiteCartasSinDeudaVencida()
    {
        var contratos = new List<ContratoMemo>
        {
            Memo("D:1", "101", 1, 1m, 500m),
            Memo("D:1", "102", 2, 2m, 300m, moneda: "DOLARES"),
            Memo("D:2", "201", 3, 1m, 0m),
        };

        var carta = Assert.Single(MemorandumCartas.Alquiler(contratos, 1m, 99m, false));

        Assert.Equal(500m, carta.TotalSoles);
        Assert.Equal(300m, carta.TotalDolares);
    }

    [Theory]
    [InlineData(5, "12345678", "20123456789", "LOCAL", "D:12345678")]
    [InlineData(5, null, "20123456789", "LOCAL", "R:20123456789")]
    [InlineData(5, " ", null, "LOCAL", "I:5")]
    [InlineData(null, null, null, " Juan  Pérez ", "N:JUAN PEREZ")]
    public void ClaveInquilino_PrimeroElDocumento(int? inquilinoId, string? dni, string? ruc, string nombre, string esperado)
    {
        Assert.Equal(esperado, MemorandumCartas.ClaveInquilino(inquilinoId, dni, ruc, nombre));
    }
}
