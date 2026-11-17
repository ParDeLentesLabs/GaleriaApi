using GaleriaApi.Application.Services.Auth;
using GaleriaApi.Domain.Entities.Auth;
using GaleriaApi.Domain.Services;
using Microsoft.Extensions.Configuration;
using Xunit;

namespace GaleriaApi.Tests;

/// <summary>
/// Sesiones de hasta 12 horas que vencen todas a las 8 p. m. de Lima, sin cierre por inactividad (pedido del 16/11/2026).
/// Lima es UTC−5: las 20:00 de Lima son la 01:00 UTC del día siguiente.
/// </summary>
public sealed class SesionCierreDiarioTests
{
    private static readonly TimeSpan Doce = TimeSpan.FromHours(12);
    private static readonly TimeSpan Ocho = TimeSpan.FromHours(20);

    private static DateTime Lima(int dia, int hora, int minuto = 0)
        => new DateTime(2026, 11, dia, hora, minuto, 0, DateTimeKind.Utc) - HoraPeru.Desfase;

    [Fact]
    public void QuienEntraDeManana_SaleALasOchoDeLaNoche()
        => Assert.Equal(Lima(16, 20), ReglasSesion.Vencimiento(Lima(16, 9), Doce, Ocho));

    [Fact]
    public void QuienEntraMuyTemprano_SaleALasDoceHoras()
        => Assert.Equal(Lima(16, 19), ReglasSesion.Vencimiento(Lima(16, 7), Doce, Ocho));

    [Fact]
    public void QuienEntraUnMinutoAntesDelCierre_SaleALasOcho()
        => Assert.Equal(Lima(16, 20), ReglasSesion.Vencimiento(Lima(16, 19, 59), Doce, Ocho));

    [Theory]
    [InlineData(20, 0)]
    [InlineData(21, 0)]
    [InlineData(23, 30)]
    public void QuienEntraDespuesDelCierre_PuedeTrabajarHastaDoceHoras(int hora, int minuto)
        => Assert.Equal(Lima(16, hora, minuto) + Doce, ReglasSesion.Vencimiento(Lima(16, hora, minuto), Doce, Ocho));

    [Fact]
    public void QuienEntraDeMadrugada_SaleALasDoceHoras()
        => Assert.Equal(Lima(17, 14), ReglasSesion.Vencimiento(Lima(17, 2), Doce, Ocho));

    [Fact]
    public void SinHoraDeCierre_SoloCuentanLasDoceHoras()
        => Assert.Equal(Lima(16, 21), ReglasSesion.Vencimiento(Lima(16, 9), Doce, null));

    [Fact]
    public void ElVencimientoSigueEnUtc()
        => Assert.Equal(DateTimeKind.Utc, ReglasSesion.Vencimiento(Lima(16, 9), Doce, Ocho).Kind);

    private static SesionService Con(params (string Clave, string Valor)[] valores)
        => new(new SesionesEnMemoria(), new SesionCache(new RelojDePrueba()), new RelojDePrueba(),
            new ConfigurationBuilder()
                .AddInMemoryCollection(valores.ToDictionary(v => v.Clave, v => (string?)v.Valor))
                .Build());

    [Fact]
    public void ConInactividadCero_NoHayCierrePorInactividad()
    {
        var s = Con(("Sesion:InactividadMinutos", "0"));
        Assert.False(s.CierrePorInactividad);
        Assert.Equal(0, s.MinutosDeInactividadParaLaPantalla);

        // Once horas sin usarla y todavía no llega a su límite: sigue vigente.
        var inicio = Lima(16, 8);
        var sesion = new SesionUsuario { SesionId = Guid.NewGuid(), UsuarioId = 1, InicioUtc = inicio, UltimaActividadUtc = inicio, ExpiraEnUtc = inicio + Doce };
        Assert.Equal(EstadoSesion.Vigente, ReglasSesion.Evaluar(sesion, inicio.AddHours(11), s.Inactividad));
        Assert.Equal(EstadoSesion.Vencida, ReglasSesion.Evaluar(sesion, inicio + Doce, s.Inactividad));
    }

    [Fact]
    public void SinConfiguracion_SiguenLosTreintaMinutosYNoHayCorte()
    {
        var s = Con();
        Assert.True(s.CierrePorInactividad);
        Assert.Equal(30, s.MinutosDeInactividadParaLaPantalla);
        Assert.Null(s.HoraDeCierre);
    }

    [Theory]
    [InlineData("20:00", 20, 0)]
    [InlineData("19:30", 19, 30)]
    public void LaHoraDeCierreSeLeeDeLaConfiguracion(string texto, int hora, int minuto)
        => Assert.Equal(new TimeSpan(hora, minuto, 0), Con(("Sesion:HoraDeCierre", texto)).HoraDeCierre);

    [Theory]
    [InlineData("")]
    [InlineData("abc")]
    [InlineData("1.00:00")]
    [InlineData("-01:00")]
    public void UnaHoraDeCierreInvalida_NoCorta(string texto)
        => Assert.Null(Con(("Sesion:HoraDeCierre", texto)).HoraDeCierre);
}
