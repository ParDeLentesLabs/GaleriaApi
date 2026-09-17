using System;
using GaleriaApi.Domain.Services;
using Xunit;

namespace GaleriaApi.Tests;

/// <summary>
/// Descuento por inicio de contrato a mitad de mes: cuánto se descuenta y a qué cuota va.
/// </summary>
public sealed class DescuentoInicioContratoTests
{
    private static readonly DateTime Inicio = new(2026, 9, 4);

    private static CuotaDescontable Cuota(
        int id, int mes, decimal monto, decimal pagado = 0, bool cancelada = false, decimal descontado = 0, int anno = 2026)
        => new(id, mes, anno, monto, pagado, cancelada, descontado);

    [Fact]
    public void Sugerido_ProrrateaLosDiasSinOcupar()
    {
        // Entra el 4: no ocupó 3 de los 30 días de septiembre.
        Assert.Equal(3, DescuentoInicioContrato.DiasSinOcupar(Inicio));
        Assert.Equal(9.25m, DescuentoInicioContrato.Sugerido(92.50m, Inicio));
    }

    [Fact]
    public void Sugerido_RedondeaLaMitadHaciaArriba()
    {
        // 3 × 72.05 ÷ 30 = 7.205: el redondeo por defecto de Math.Round (al par) daba 7.20.
        Assert.Equal(7.21m, DescuentoInicioContrato.Sugerido(72.05m, Inicio));
        Assert.Equal(7.80m, DescuentoInicioContrato.Sugerido(77.95m, Inicio));
    }

    [Fact]
    public void Sugerido_UsaLosDiasDelMes()
    {
        // Febrero 2027 tiene 28 días: entra el 15, no ocupó 14 → la mitad.
        Assert.Equal(50m, DescuentoInicioContrato.Sugerido(100m, new DateTime(2027, 2, 15)));
    }

    [Fact]
    public void Sugerido_SinMantenimientoEsCero()
    {
        Assert.Equal(0m, DescuentoInicioContrato.Sugerido(0m, Inicio));
    }

    [Fact]
    public void MantenimientoDelMes_SumaElImporteOriginal()
    {
        // Una cuota ya descontada cuenta con lo que se generó, no con lo que queda.
        var cuotas = new[] { Cuota(1, 9, 45m, descontado: 5m), Cuota(2, 10, 50m) };
        Assert.Equal(50m, DescuentoInicioContrato.MantenimientoDelMes(cuotas, Inicio));
    }

    [Fact]
    public void Destino_EsLaCuotaDelMesSiEstaPendiente()
    {
        var cuotas = new[] { Cuota(1, 9, 92.50m), Cuota(2, 10, 92.50m) };
        Assert.Equal(1, DescuentoInicioContrato.Destino(cuotas, Inicio, 9.25m)?.CuotaId);
    }

    [Fact]
    public void Destino_PasaAlMesSiguienteSiElMesYaSeCobro()
    {
        var cuotas = new[] { Cuota(1, 9, 50m, pagado: 50m, cancelada: true), Cuota(2, 10, 50m) };
        Assert.Equal(2, DescuentoInicioContrato.Destino(cuotas, Inicio, 5m)?.CuotaId);
    }

    [Fact]
    public void Destino_NoDejaEnCeroUnaCuotaSinPagos()
    {
        var cuotas = new[] { Cuota(1, 9, 5m) };
        Assert.Null(DescuentoInicioContrato.Destino(cuotas, Inicio, 5m));
    }

    [Fact]
    public void Destino_SaldaUnaCuotaConPagosParciales()
    {
        // Mantenimiento 50, pagó 45: el descuento de 5 la deja saldada y se cancela.
        var cuota = Cuota(1, 9, 50m, pagado: 45m);
        var destino = DescuentoInicioContrato.Destino(new[] { cuota }, Inicio, 5m);
        Assert.Equal(1, destino?.CuotaId);
        Assert.True(DescuentoInicioContrato.QuedaSaldada(cuota, 5m));
    }

    [Fact]
    public void Destino_SaltaLaCuotaQueNoAlcanzaYUsaLaSiguiente()
    {
        // Septiembre tiene saldo 3 (pagó 47): no alcanza para 5, va a octubre.
        var cuotas = new[] { Cuota(1, 9, 50m, pagado: 47m), Cuota(2, 10, 50m) };
        Assert.Equal(2, DescuentoInicioContrato.Destino(cuotas, Inicio, 5m)?.CuotaId);
    }

    [Fact]
    public void Destino_IgnoraCuotasAnterioresAlInicio()
    {
        var cuotas = new[] { Cuota(1, 8, 50m), Cuota(2, 9, 50m, cancelada: true, pagado: 50m) };
        Assert.Null(DescuentoInicioContrato.Destino(cuotas, Inicio, 5m));
    }

    [Fact]
    public void Destino_OrdenaPorPeriodoAunqueCambieElAnno()
    {
        var inicio = new DateTime(2026, 12, 10);
        var cuotas = new[]
        {
            Cuota(3, 1, 80m, anno: 2027),
            Cuota(1, 12, 80m, pagado: 80m, cancelada: true),
            Cuota(2, 2, 80m, anno: 2027),
        };
        Assert.Equal(3, DescuentoInicioContrato.Destino(cuotas, inicio, 23.23m)?.CuotaId);
    }

    [Theory]
    [InlineData(0, "mayor que cero")]
    [InlineData(-1, "mayor que cero")]
    [InlineData(1.234, "dos decimales")]
    [InlineData(60, "no puede pasar")]
    public void Validar_RechazaImportesInvalidos(double descuento, string mensaje)
    {
        var error = DescuentoInicioContrato.Validar((decimal)descuento, 50m);
        Assert.NotNull(error);
        Assert.Contains(mensaje, error);
    }

    [Fact]
    public void Validar_SinMantenimientoNoSeAplica()
    {
        Assert.Contains("No hay mantenimiento", DescuentoInicioContrato.Validar(5m, 0m));
    }

    [Fact]
    public void Validar_AceptaUnImporteCorrecto()
    {
        Assert.Null(DescuentoInicioContrato.Validar(5.50m, 50m));
    }

    [Fact]
    public void Estado_DistingueCadaCaso()
    {
        var pendiente = new[] { Cuota(1, 9, 50m) };
        var cobrado = new[] { Cuota(1, 9, 50m, pagado: 50m, cancelada: true) };

        Assert.Equal(EstadoDescuentoInicio.PorAplicar,
            DescuentoInicioContrato.Estado(pendiente, Inicio, 5m, aplicado: false));
        Assert.Equal(EstadoDescuentoInicio.Aplicado,
            DescuentoInicioContrato.Estado(pendiente, Inicio, 5m, aplicado: true));
        Assert.Equal(EstadoDescuentoInicio.SinMantenimiento,
            DescuentoInicioContrato.Estado(Array.Empty<CuotaDescontable>(), Inicio, 0m, aplicado: false));
        Assert.Equal(EstadoDescuentoInicio.SinDeudaPendiente,
            DescuentoInicioContrato.Estado(cobrado, Inicio, 5m, aplicado: false));
    }
}
