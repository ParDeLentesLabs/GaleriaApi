using System.Linq;
using GaleriaApi.Domain.Entities;
using GaleriaApi.Domain.Services;
using Xunit;

namespace GaleriaApi.Tests;

/// <summary>
/// Regla de reparto de un cobro entre las cuotas. Es la base de los pagos parciales:
/// de ella dependen el saldo por cuota, el historial del recibo y el reporte de deudores.
/// </summary>
public sealed class DistribucionPagoCuotasTests
{
    private static CuotaSaldo Cuota(int id, decimal monto, decimal pagado = 0) => new(id, monto, pagado);

    [Fact]
    public void PagoParcial_DejaLaCuotaConSaldo()
    {
        var cuotas = new[] { Cuota(1, 1000m) };

        var r = DistribucionPagoCuotas.Distribuir(cuotas, 500m,
            [new PagoCuotaAsignacion(1, 500m)]);

        var aplicacion = Assert.Single(r);
        Assert.Equal(1, aplicacion.CuotaId);
        Assert.Equal(500m, aplicacion.Monto);
        Assert.Equal(500m, aplicacion.SaldoQueda);
    }

    [Fact]
    public void SegundoPagoParcial_CancelaLaCuota()
    {
        // La cuota ya tiene 500 cobrados de un pago anterior.
        var cuotas = new[] { Cuota(1, 1000m, pagado: 500m) };

        var r = DistribucionPagoCuotas.Distribuir(cuotas, 500m,
            [new PagoCuotaAsignacion(1, 500m)]);

        var aplicacion = Assert.Single(r);
        Assert.Equal(500m, aplicacion.Monto);
        Assert.Equal(0m, aplicacion.SaldoQueda);
    }

    [Fact]
    public void NoAplicaMasQueElSaldoDeLaCuota()
    {
        var cuotas = new[] { Cuota(1, 1000m, pagado: 800m) };

        var r = DistribucionPagoCuotas.Distribuir(cuotas, 500m,
            [new PagoCuotaAsignacion(1, 500m)]);

        var aplicacion = Assert.Single(r);
        Assert.Equal(200m, aplicacion.Monto);
        Assert.Equal(0m, aplicacion.SaldoQueda);
    }

    [Fact]
    public void AsignarMasQueElMontoCobrado_Falla()
    {
        var cuotas = new[] { Cuota(1, 1000m), Cuota(2, 1000m) };

        Assert.Throws<InvalidOperationException>(() =>
            DistribucionPagoCuotas.Distribuir(cuotas, 500m,
                [new PagoCuotaAsignacion(1, 400m), new PagoCuotaAsignacion(2, 400m)]));
    }

    [Fact]
    public void SinDetalle_RepartePorAntiguedadYDejaParcialLaUltima()
    {
        var cuotas = new[] { Cuota(1, 600m), Cuota(2, 600m), Cuota(3, 600m) };

        var r = DistribucionPagoCuotas.Distribuir(cuotas, 900m);

        Assert.Equal(2, r.Count);
        Assert.Equal((1, 600m, 0m), (r[0].CuotaId, r[0].Monto, r[0].SaldoQueda));
        Assert.Equal((2, 300m, 300m), (r[1].CuotaId, r[1].Monto, r[1].SaldoQueda));
    }

    [Fact]
    public void PagarVariasCuotasALaVez_UnaCompletaYOtraParcial()
    {
        var cuotas = new[] { Cuota(1, 1000m, pagado: 500m), Cuota(2, 1000m) };

        var r = DistribucionPagoCuotas.Distribuir(cuotas, 1000m,
            [new PagoCuotaAsignacion(1, 500m), new PagoCuotaAsignacion(2, 500m)]);

        Assert.Equal(2, r.Count);
        Assert.Equal(0m, r[0].SaldoQueda);    // se cancela la que estaba a medias
        Assert.Equal(500m, r[1].SaldoQueda);  // la del mes siguiente queda parcial
    }

    [Fact]
    public void MontoCeroONegativo_NoAplicaNada()
    {
        var cuotas = new[] { Cuota(1, 1000m) };

        Assert.Empty(DistribucionPagoCuotas.Distribuir(cuotas, 0m));
        Assert.Empty(DistribucionPagoCuotas.Distribuir(cuotas, -100m));
    }

    [Fact]
    public void CuotasYaCanceladas_NoRecibenImporte()
    {
        var cuotas = new[] { Cuota(1, 500m, pagado: 500m), Cuota(2, 500m) };

        var r = DistribucionPagoCuotas.Distribuir(cuotas, 500m);

        var aplicacion = Assert.Single(r);
        Assert.Equal(2, aplicacion.CuotaId);
    }

    [Fact]
    public void ImporteMayorQueLaDeuda_SoloAplicaLoQueSeDebe()
    {
        var cuotas = new[] { Cuota(1, 300m) };

        var r = DistribucionPagoCuotas.Distribuir(cuotas, 1000m);

        var aplicacion = Assert.Single(r);
        Assert.Equal(300m, aplicacion.Monto);
        Assert.Equal(0m, aplicacion.SaldoQueda);
    }

    [Fact]
    public void CuotaDesconocida_SeIgnora()
    {
        var cuotas = new[] { Cuota(1, 500m) };

        var r = DistribucionPagoCuotas.Distribuir(cuotas, 500m,
            [new PagoCuotaAsignacion(99, 500m)]);

        Assert.Empty(r);
    }
    [Fact]
    public void AsignarExactamenteElSaldo_SeAcepta()
    {
        var cuotas = new[] { Cuota(1, 220m, pagado: 132m) };
        var r = DistribucionPagoCuotas.Distribuir(cuotas, 88m, new[] { new PagoCuotaAsignacion(1, 88m) });

        Assert.Single(r);
        Assert.Equal(88m, r[0].Monto);
        Assert.Equal(0m, r[0].SaldoQueda);
    }

    [Fact]
    public void CobrarDeMasSinAsignaciones_SigueSiendoValido()
    {
        // Pagar por adelantado se hace con el reparto automatico: se aplica lo que
        // alcanza y el resto queda como pago libre. Eso no cambia.
        var cuotas = new[] { Cuota(1, 100m), Cuota(2, 100m) };
        var r = DistribucionPagoCuotas.Distribuir(cuotas, 500m);

        Assert.Equal(2, r.Count);
        Assert.Equal(200m, r.Sum(x => x.Monto));
    }

    // Sin «aceptar sobrante» (B-10): lo que no cabe en la cuota elegida no queda en el recibo sin aplicar.

    [Fact]
    public void SinAceptarSobrante_UnaCuotaQueRecibeMasQueSuSaldo_Falla()
    {
        var cuotas = new[] { Cuota(1, 1000m), Cuota(2, 1000m) };

        var ex = Assert.Throws<InvalidOperationException>(() =>
            DistribucionPagoCuotas.Distribuir(cuotas, 1500m, new[] { new PagoCuotaAsignacion(1, 1500m) }, aceptarSobrante: false));

        Assert.Contains("saldo", ex.Message);
    }

    [Fact]
    public void SinAceptarSobrante_CuotaYaCobrada_Falla()
    {
        // El cobro repetido: la cuota ya no está entre las pendientes de la tienda.
        Assert.Throws<InvalidOperationException>(() =>
            DistribucionPagoCuotas.Distribuir(Array.Empty<CuotaSaldo>(), 500m, new[] { new PagoCuotaAsignacion(7, 500m) }, aceptarSobrante: false));
        Assert.Throws<InvalidOperationException>(() =>
            DistribucionPagoCuotas.Distribuir(new[] { Cuota(1, 500m) }, 500m, new[] { new PagoCuotaAsignacion(7, 500m) }, aceptarSobrante: false));
    }

    [Fact]
    public void SinAceptarSobrante_ElSaldoJusto_SeAcepta()
    {
        var cuotas = new[] { Cuota(1, 1000m, pagado: 400m) };

        var r = DistribucionPagoCuotas.Distribuir(cuotas, 600m, new[] { new PagoCuotaAsignacion(1, 600m) }, aceptarSobrante: false);

        var aplicacion = Assert.Single(r);
        Assert.Equal(600m, aplicacion.Monto);
        Assert.Equal(0m, aplicacion.SaldoQueda);
    }

    // P-01 (10/12/2026): con cuotas marcadas, cobrar más de lo repartido entre ellas ya no se graba.

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void CobrarMasDeLoRepartidoEntreLasCuotasMarcadas_Falla(bool aceptarSobrante)
    {
        var cuotas = new[] { Cuota(1, 1000m, pagado: 400m), Cuota(2, 1000m) };

        var ex = Assert.Throws<InvalidOperationException>(() =>
            DistribucionPagoCuotas.Distribuir(cuotas, 900m, new[] { new PagoCuotaAsignacion(1, 600m) }, aceptarSobrante));

        Assert.Equal(DistribucionPagoCuotas.MensajeRepartoIncompleto(900m, 600m), ex.Message);
    }

    [Fact]
    public void RepartirExactamenteElMontoEntreVariasCuotas_SeAcepta()
    {
        var cuotas = new[] { Cuota(1, 1000m), Cuota(2, 1000m) };

        var r = DistribucionPagoCuotas.Distribuir(cuotas, 1500m,
            new[] { new PagoCuotaAsignacion(1, 1000m), new PagoCuotaAsignacion(2, 500m) }, aceptarSobrante: false);

        Assert.Equal(1500m, r.Sum(x => x.Monto));
    }

    [Fact]
    public void ConAceptarSobrante_SigueRecortandoAlSaldo()
    {
        var cuotas = new[] { Cuota(1, 1000m) };

        var r = DistribucionPagoCuotas.Distribuir(cuotas, 1500m, new[] { new PagoCuotaAsignacion(1, 1500m) }, aceptarSobrante: true);

        Assert.Equal(1000m, Assert.Single(r).Monto);
    }
}
