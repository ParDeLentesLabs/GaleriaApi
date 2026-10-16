using GaleriaApi.Application.Dtos;
using GaleriaApi.Application.Services;
using Xunit;

namespace GaleriaApi.Tests;

/// <summary>
/// El resumen del reporte «Cobros y Anulaciones»: cuánto se cobró, cuánto se anuló, por día, concepto y cajero, y qué pasó con la deuda de
/// cada anulado. Son cuentas puras sobre los recibos que trae la consulta: aquí se prueban sin base. La consulta misma (re-cobros,
/// anulaciones por día, filtros) se prueba de punta a punta contra la copia Galeria123 con
/// <c>qa-123/herramientas/api/flujo_anulacion_pagos.py</c>.
/// </summary>
public sealed class CobrosAnulacionesCalculoTests
{
    private static readonly DateTime Desde = new(2026, 10, 1);
    private static readonly DateTime Hasta = new(2026, 10, 31);

    private static ReciboCruceDto Recibo(
        int id,
        int dia,
        decimal soles = 500m,
        string grupo = "ALQUILER",
        string cajero = "Fredy",
        bool anulado = false,
        decimal dolares = 0m,
        int cuotas = 0,
        int cobradasDeNuevo = 0,
        string? periodo = null,
        string? cobradoDeNuevoCon = null) => new()
    {
        MovimientoId = id,
        Recibo = $"CO-{id:D5}",
        Fecha = new DateTime(2026, 10, dia),
        Tienda = "101",
        Reg = 52861,
        Grupo = grupo,
        Cajero = cajero,
        Moneda = dolares > 0 ? "DOLARES" : "SOLES",
        Monto = dolares > 0 ? dolares : soles,
        IngresoSoles = soles,
        IngresoDolares = dolares,
        Anulado = anulado,
        FechaAnulacion = anulado ? new DateTime(2026, 10, dia).AddDays(1) : null,
        AnuladoEl = anulado ? new DateTime(2026, 10, dia, 16, 30, 0).AddDays(1) : null,
        AnuladoPor = anulado ? "Andrea" : null,
        Motivo = anulado ? "Se cobró dos veces" : null,
        Periodo = periodo,
        Cuotas = cuotas,
        CuotasCobradasDeNuevo = cobradasDeNuevo,
        CobradoDeNuevoCon = cobradoDeNuevoCon,
    };

    private static CruceDatosDto Datos(IEnumerable<ReciboCruceDto> recibos, params (DateTime Dia, int Cantidad, int DeAnteriores)[] anulaciones)
        => new() { Recibos = recibos.ToList(), AnulacionesPorDia = anulaciones };

    [Fact]
    public void SinCobros_TodoEnCero_SinDivisionPorCero()
    {
        var r = CobrosAnulacionesCalculo.Armar(Datos([]), Desde, Hasta);

        Assert.Equal(0, r.Emitidos.Cantidad);
        Assert.Equal(0m, r.PorcentajeAnulado);
        Assert.Empty(r.PorDia);
        Assert.Empty(r.PorConcepto);
        Assert.Empty(r.PorCajero);
        Assert.Empty(r.RecibosAnulados);
        Assert.Equal(Desde, r.Desde);
        Assert.Equal(Hasta, r.Hasta);
    }

    [Fact]
    public void Totales_EmitidosEsVigentesMasAnulados_YElPorcentajeEsPorCantidad()
    {
        var recibos = new[]
        {
            Recibo(1, 5, 500m),
            Recibo(2, 5, 300m),
            Recibo(3, 6, 200m, anulado: true),
            Recibo(4, 7, 0m, dolares: 25m),
        };

        var r = CobrosAnulacionesCalculo.Armar(Datos(recibos), Desde, Hasta);

        Assert.Equal(4, r.Emitidos.Cantidad);
        Assert.Equal(1000m, r.Emitidos.Soles);
        Assert.Equal(25m, r.Emitidos.Dolares);

        Assert.Equal(3, r.Vigentes.Cantidad);
        Assert.Equal(800m, r.Vigentes.Soles);

        Assert.Equal(1, r.Anulados.Cantidad);
        Assert.Equal(200m, r.Anulados.Soles);

        Assert.Equal(r.Emitidos.Soles, r.Vigentes.Soles + r.Anulados.Soles);
        Assert.Equal(25.0m, r.PorcentajeAnulado);
    }

    [Fact]
    public void PorDia_UnaFilaPorDiaConCobros_ConLoCobradoLoVigenteYLoAnulado()
    {
        var recibos = new[]
        {
            Recibo(1, 5, 500m),
            Recibo(2, 5, 300m, anulado: true),
            Recibo(3, 7, 100m),
        };

        var r = CobrosAnulacionesCalculo.Armar(Datos(recibos), Desde, Hasta);

        Assert.Equal(2, r.PorDia.Count);
        var cinco = r.PorDia[0];
        Assert.Equal(new DateTime(2026, 10, 5), cinco.Fecha);
        Assert.Equal("2026-10-05", cinco.Etiqueta);
        Assert.Equal(800m, cinco.Emitidos.Soles);
        Assert.Equal(500m, cinco.Vigentes.Soles);
        Assert.Equal(300m, cinco.Anulados.Soles);
        Assert.Equal(50.0m, cinco.PorcentajeAnulado);

        Assert.Equal(new DateTime(2026, 10, 7), r.PorDia[1].Fecha);
        Assert.Equal(0m, r.PorDia[1].PorcentajeAnulado);
    }

    [Fact]
    public void PorDia_DosFilasDelMismoDiaDeAnulaciones_SeSuman_SinTumbarElReporte()
    {
        var recibos = new[] { Recibo(1, 5, 500m) };

        var r = CobrosAnulacionesCalculo.Armar(
            Datos(recibos, (new DateTime(2026, 10, 5), 1, 0), (new DateTime(2026, 10, 5, 14, 30, 0), 2, 1)),
            Desde, Hasta);

        Assert.Single(r.PorDia);
        Assert.Equal(3, r.PorDia[0].AnulacionesDelDia);
        Assert.Equal(3, r.AnulacionesHechasEnElPeriodo);
        Assert.Equal(1, r.AnulacionesDeCobrosAnteriores);
    }

    [Fact]
    public void PorDia_UnDiaSoloConAnulaciones_TambienSale_ConSusAnulacionesHechas()
    {
        // El 12 no se cobró nada, pero ese día se anularon dos recibos de otras fechas (una de ellas anterior al período).
        var recibos = new[] { Recibo(1, 5, 500m) };

        var r = CobrosAnulacionesCalculo.Armar(
            Datos(recibos, (new DateTime(2026, 10, 12), 2, 1), (new DateTime(2026, 10, 5), 1, 0)),
            Desde, Hasta);

        Assert.Equal([new DateTime(2026, 10, 5), new DateTime(2026, 10, 12)], r.PorDia.Select(f => f.Fecha!.Value).ToArray());
        Assert.Equal(1, r.PorDia[0].AnulacionesDelDia);
        Assert.Equal(1, r.PorDia[0].Emitidos.Cantidad);

        var doce = r.PorDia[1];
        Assert.Equal(2, doce.AnulacionesDelDia);
        Assert.Equal(0, doce.Emitidos.Cantidad);
        Assert.Equal(0m, doce.PorcentajeAnulado);

        Assert.Equal(3, r.AnulacionesHechasEnElPeriodo);
        Assert.Equal(1, r.AnulacionesDeCobrosAnteriores);
    }

    [Fact]
    public void PorConcepto_AgrupaSinImportarMayusculas_YOrdenaPorCantidad()
    {
        var recibos = new[]
        {
            Recibo(1, 5, 500m, grupo: "alquiler"),
            Recibo(2, 5, 300m, grupo: "ALQUILER", anulado: true),
            Recibo(3, 6, 80m, grupo: "MANTENIMIENTO"),
            Recibo(4, 6, 90m, grupo: " "),
        };

        var r = CobrosAnulacionesCalculo.Armar(Datos(recibos), Desde, Hasta);

        Assert.Equal(["ALQUILER", "(sin concepto)", "MANTENIMIENTO"], r.PorConcepto.Select(f => f.Etiqueta).ToArray());
        var alquiler = r.PorConcepto[0];
        Assert.Equal(2, alquiler.Emitidos.Cantidad);
        Assert.Equal(300m, alquiler.Anulados.Soles);
        Assert.Equal(50.0m, alquiler.PorcentajeAnulado);
        Assert.Null(alquiler.Fecha);
    }

    [Fact]
    public void PorCajero_QuienMasAnulaSeVeEnSuPorcentaje()
    {
        var recibos = new[]
        {
            Recibo(1, 5, cajero: "Fredy"),
            Recibo(2, 5, cajero: "Fredy"),
            Recibo(3, 5, cajero: "Fredy"),
            Recibo(4, 6, cajero: "Cleison", anulado: true),
            Recibo(5, 6, cajero: "Cleison"),
            Recibo(6, 6, cajero: ""),
        };

        var r = CobrosAnulacionesCalculo.Armar(Datos(recibos), Desde, Hasta);

        Assert.Equal(["Fredy", "Cleison", "(sin usuario)"], r.PorCajero.Select(f => f.Etiqueta).ToArray());
        Assert.Equal(0m, r.PorCajero.Single(f => f.Etiqueta == "Fredy").PorcentajeAnulado);
        Assert.Equal(50.0m, r.PorCajero.Single(f => f.Etiqueta == "Cleison").PorcentajeAnulado);
    }

    [Theory]
    [InlineData(0, 0, false, EstadosCobro.SinCuotas)]
    [InlineData(0, 0, true, EstadosCobro.SinCuotas)]
    [InlineData(1, 1, false, EstadosCobro.VueltoACobrar)]
    [InlineData(3, 3, true, EstadosCobro.VueltoACobrar)]
    [InlineData(3, 1, false, EstadosCobro.EnParte)]
    [InlineData(2, 0, true, EstadosCobro.EnParte)]    // un pago a cuenta de otro recibo vigente: algo se cobró, la cuota sigue abierta
    [InlineData(2, 0, false, EstadosCobro.SinCobrar)]
    public void EstadoCobro_DiceQuePasoConLaDeudaDelAnulado(int cuotas, int cobradasDeNuevo, bool pagosPosteriores, string esperado)
        => Assert.Equal(esperado, CobrosAnulacionesCalculo.EstadoCobro(cuotas, cobradasDeNuevo, pagosPosteriores));

    [Fact]
    public void SinVolverACobrar_SumaLosAnuladosSinCobrarYLosCobradosEnParte_NoLosQueNoPagabanCuotas()
    {
        var recibos = new[]
        {
            Recibo(1, 5, 500m, anulado: true, cuotas: 1, cobradasDeNuevo: 1),   // vuelto a cobrar
            Recibo(2, 6, 300m, anulado: true, cuotas: 2, cobradasDeNuevo: 0),   // sin cobrar
            Recibo(3, 7, 200m, anulado: true, cuotas: 2, cobradasDeNuevo: 1),   // en parte (una cuota completa)
            Recibo(4, 8, 70m, anulado: true),                                    // no pagaba cuotas
            Recibo(5, 9, 40m),
            Recibo(6, 9, 60m, anulado: true, cuotas: 1, cobradoDeNuevoCon: "CO-00099"), // en parte (un pago a cuenta)
        };

        var r = CobrosAnulacionesCalculo.Armar(Datos(recibos), Desde, Hasta);

        Assert.Equal(5, r.Anulados.Cantidad);
        Assert.Equal(3, r.SinVolverACobrar.Cantidad);
        Assert.Equal(560m, r.SinVolverACobrar.Soles);
    }

    [Fact]
    public void RecibosAnulados_SoloLosAnulados_ElMasRecienteAnuladoPrimero_ConSuEstadoYSuPeriodo()
    {
        var recibos = new[]
        {
            Recibo(1, 5, 500m, anulado: true, cuotas: 1, cobradasDeNuevo: 1, periodo: "Oct 2026"),
            Recibo(2, 5, 300m),
            Recibo(3, 9, 200m, anulado: true, cuotas: 2, periodo: "Oct 2026, Nov 2026"),
        };

        var r = CobrosAnulacionesCalculo.Armar(Datos(recibos), Desde, Hasta);

        Assert.Equal(["CO-00003", "CO-00001"], r.RecibosAnulados.Select(a => a.Recibo).ToArray());
        Assert.Equal(EstadosCobro.SinCobrar, r.RecibosAnulados[0].EstadoCobro);
        Assert.Equal("Oct 2026, Nov 2026", r.RecibosAnulados[0].Periodo);
        Assert.Equal(EstadosCobro.VueltoACobrar, r.RecibosAnulados[1].EstadoCobro);
        Assert.Equal("Andrea", r.RecibosAnulados[0].AnuladoPor);
        Assert.Equal("Se cobró dos veces", r.RecibosAnulados[0].Motivo);
    }

    [Theory]
    [InlineData(0, 0, 0)]
    [InlineData(1, 3, 33.3)]
    [InlineData(2, 3, 66.7)]
    [InlineData(1, 8, 12.5)]
    [InlineData(5, 5, 100)]
    public void Porcentaje_UnDecimal_YCeroSiNoHayCobros(int parte, int total, double esperado)
        => Assert.Equal((decimal)esperado, CobrosAnulacionesCalculo.Porcentaje(parte, total));
}
