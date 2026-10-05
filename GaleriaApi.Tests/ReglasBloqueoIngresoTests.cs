using GaleriaApi.Domain.Services;
using Xunit;

namespace GaleriaApi.Tests;

/// <summary>
/// S-09: 5 contraseñas incorrectas seguidas bloquean la cuenta 5 minutos; otras 5 después la bloquean hasta que un
/// SuperAdmin la desbloquee. Las reglas son funciones puras: aquí se prueban sin base ni servicio.
/// </summary>
public sealed class ReglasBloqueoIngresoTests
{
    private static readonly DateTimeOffset Ahora = new(2026, 10, 4, 15, 0, 0, TimeSpan.Zero);

    private static (EstadoBloqueo Estado, ResultadoFallo Ultimo) Fallar(EstadoBloqueo estado, int veces, DateTimeOffset desde)
    {
        var resultado = ResultadoFallo.Fallo;
        for (var i = 0; i < veces; i++)
        {
            (estado, resultado) = ReglasBloqueoIngreso.RegistrarFallo(estado, desde);
        }

        return (estado, resultado);
    }

    [Fact]
    public void CuatroFallos_NoBloquean_ElQuintoBloqueaCincoMinutos()
    {
        var (estado, ultimo) = Fallar(EstadoBloqueo.Limpio, 4, Ahora);
        Assert.Equal(ResultadoFallo.Fallo, ultimo);
        Assert.Equal(4, estado.Intentos);
        Assert.False(ReglasBloqueoIngreso.EstaBloqueadaPorTiempo(estado, Ahora));

        (estado, ultimo) = ReglasBloqueoIngreso.RegistrarFallo(estado, Ahora);

        Assert.Equal(ResultadoFallo.BloqueoTemporal, ultimo);
        Assert.Equal(0, estado.Intentos);
        Assert.Equal(1, estado.Rondas);
        Assert.False(estado.CuentaBloqueada);
        Assert.Equal(Ahora.AddMinutes(5), estado.BloqueadoHasta);
        Assert.True(ReglasBloqueoIngreso.EstaBloqueadaPorTiempo(estado, Ahora.AddMinutes(4)));
        Assert.False(ReglasBloqueoIngreso.EstaBloqueadaPorTiempo(estado, Ahora.AddMinutes(5)));
    }

    [Fact]
    public void OtrasCincoFallosDespuesDelBloqueo_BloqueanLaCuenta()
    {
        var (estado, _) = Fallar(EstadoBloqueo.Limpio, 5, Ahora);
        var despues = Ahora.AddMinutes(6);

        var (final, ultimo) = Fallar(estado, 5, despues);

        Assert.Equal(ResultadoFallo.CuentaBloqueada, ultimo);
        Assert.True(final.CuentaBloqueada);
        Assert.Null(final.BloqueadoHasta);
    }

    [Fact]
    public void CuatroFallosDeLaSegundaRonda_TodaviaNoBloqueanLaCuenta()
    {
        var (estado, _) = Fallar(EstadoBloqueo.Limpio, 5, Ahora);

        var (final, ultimo) = Fallar(estado, 4, Ahora.AddMinutes(6));

        Assert.Equal(ResultadoFallo.Fallo, ultimo);
        Assert.False(final.CuentaBloqueada);
        Assert.Equal(4, final.Intentos);
        Assert.Equal(1, final.Rondas);
    }

    [Fact]
    public void UnaCuentaYaBloqueada_NoCambia()
    {
        var bloqueada = new EstadoBloqueo(0, null, 2, true, Ahora);

        var (nuevo, resultado) = ReglasBloqueoIngreso.RegistrarFallo(bloqueada, Ahora.AddHours(1));

        Assert.Equal(ResultadoFallo.CuentaBloqueada, resultado);
        Assert.Equal(bloqueada, nuevo);
    }

    [Fact]
    public void LosFallosDeHaceMasDeUnDia_NoSuman()
    {
        // Cuatro errores de tipeo ayer, otro hoy: no es la quinta vez, es el primero de hoy.
        var (estado, _) = Fallar(EstadoBloqueo.Limpio, 4, Ahora);

        var (nuevo, resultado) = ReglasBloqueoIngreso.RegistrarFallo(estado, Ahora.AddHours(25));

        Assert.Equal(ResultadoFallo.Fallo, resultado);
        Assert.Equal(1, nuevo.Intentos);
    }

    [Fact]
    public void UnaRondaVieja_NoLlevaALaCuentaBloqueadaSemanasDespues()
    {
        var (estado, _) = Fallar(EstadoBloqueo.Limpio, 5, Ahora);

        // Un mes después otras cinco equivocaciones: es una ronda nueva, no la segunda.
        var (final, ultimo) = Fallar(estado, 5, Ahora.AddDays(30));

        Assert.Equal(ResultadoFallo.BloqueoTemporal, ultimo);
        Assert.False(final.CuentaBloqueada);
        Assert.Equal(1, final.Rondas);
    }

    [Theory]
    [InlineData(1, false)]
    [InlineData(2, false)]
    [InlineData(3, true)]
    [InlineData(4, true)]
    public void DesdeElTercerFallo_SeDiceCuantosIntentosQuedan(int fallos, bool avisa)
    {
        var (estado, resultado) = Fallar(EstadoBloqueo.Limpio, fallos, Ahora);

        var mensaje = ReglasBloqueoIngreso.MensajeDeFallo(estado, resultado);

        Assert.Equal(avisa, mensaje is not null);
        if (avisa) Assert.Contains($"{5 - fallos} intento", mensaje);
    }

    [Fact]
    public void EnLaSegundaRonda_ElAvisoDiceQueLaCuentaQuedaraBloqueada()
    {
        var (estado, _) = Fallar(EstadoBloqueo.Limpio, 5, Ahora);
        var (segunda, resultado) = Fallar(estado, 3, Ahora.AddMinutes(6));

        var mensaje = ReglasBloqueoIngreso.MensajeDeFallo(segunda, resultado);

        Assert.Contains("desbloquee", mensaje);
    }

    [Fact]
    public void ElMensajeDelBloqueoTemporal_DiceLosMinutosQueFaltan()
    {
        var (estado, _) = Fallar(EstadoBloqueo.Limpio, 5, Ahora);

        Assert.Contains("5 minutos", ReglasBloqueoIngreso.MensajeBloqueoTemporal(estado, Ahora));
        Assert.Contains("1 minuto.", ReglasBloqueoIngreso.MensajeBloqueoTemporal(estado, Ahora.AddMinutes(4).AddSeconds(10)));
    }

    [Fact]
    public void ReiniciarEsNecesarioSoloSiHayAlgo()
    {
        Assert.False(EstadoBloqueo.Limpio.HayAlgoQueReiniciar);
        Assert.True(EstadoBloqueo.Limpio with { Intentos = 1 } is { HayAlgoQueReiniciar: true });
        Assert.True(EstadoBloqueo.Limpio with { Rondas = 1 } is { HayAlgoQueReiniciar: true });
        Assert.True(EstadoBloqueo.Limpio with { CuentaBloqueada = true } is { HayAlgoQueReiniciar: true });
    }
}

public sealed class ReglasSesionYSuperAdminTests
{
    private static readonly DateTime Ahora = new(2026, 10, 4, 15, 0, 0, DateTimeKind.Utc);
    private static readonly TimeSpan Media = TimeSpan.FromMinutes(30);

    private static GaleriaApi.Domain.Entities.Auth.SesionUsuario Sesion() => new()
    {
        SesionId = Guid.NewGuid(),
        UsuarioId = 7,
        InicioUtc = Ahora,
        UltimaActividadUtc = Ahora,
        ExpiraEnUtc = Ahora.AddHours(12),
    };

    [Fact]
    public void LaSesionVigente_EsVigente()
        => Assert.Equal(EstadoSesion.Vigente, ReglasSesion.Evaluar(Sesion(), Ahora.AddMinutes(29), Media));

    [Fact]
    public void SinUsarla30Minutos_SeCierraPorInactividad()
        => Assert.Equal(EstadoSesion.Inactiva, ReglasSesion.Evaluar(Sesion(), Ahora.AddMinutes(30), Media));

    [Fact]
    public void AlLlegarAlLimite_VenceAunqueSeEstéUsando()
    {
        var sesion = Sesion();
        sesion.UltimaActividadUtc = Ahora.AddHours(12).AddMinutes(-1);

        Assert.Equal(EstadoSesion.Vencida, ReglasSesion.Evaluar(sesion, Ahora.AddHours(12), Media));
    }

    [Fact]
    public void UnaSesionCerrada_YUnaQueNoExiste_NoSirven()
    {
        var cerrada = Sesion();
        cerrada.CerradaEnUtc = Ahora;
        cerrada.MotivoCierre = MotivosCierreSesion.Administrador;

        Assert.Equal(EstadoSesion.Cerrada, ReglasSesion.Evaluar(cerrada, Ahora, Media));
        Assert.Equal(EstadoSesion.NoExiste, ReglasSesion.Evaluar(null, Ahora, Media));
    }

    [Theory]
    [InlineData(MotivosCierreSesion.Administrador, "administrador")]
    [InlineData(MotivosCierreSesion.Permisos, "permisos")]
    [InlineData(MotivosCierreSesion.Clave, "clave")]
    [InlineData(MotivosCierreSesion.Estado, "ya no está activo")]
    [InlineData(MotivosCierreSesion.Bloqueo, "bloqueada")]
    public void CadaMotivoDeCierre_TieneSuTexto(string motivo, string contiene)
    {
        var (codigo, mensaje) = ReglasSesion.Respuesta(EstadoSesion.Cerrada, motivo, Media);

        Assert.Equal("SESION_CERRADA", codigo);
        Assert.Contains(contiene, mensaje);
    }

    [Fact]
    public void InactivaYVencida_TienenSusCodigos()
    {
        Assert.Equal("SESION_INACTIVA", ReglasSesion.Respuesta(EstadoSesion.Inactiva, null, Media).Codigo);
        Assert.Equal("SESION_EXPIRADA", ReglasSesion.Respuesta(EstadoSesion.Vencida, null, Media).Codigo);
        Assert.Equal("SESION_INVALIDA", ReglasSesion.Respuesta(EstadoSesion.NoExiste, null, Media).Codigo);
        Assert.Contains("30 minutos", ReglasSesion.Respuesta(EstadoSesion.Inactiva, null, Media).Mensaje);
    }

    [Fact]
    public void SuperAdmin_ComoMuchoTres()
    {
        Assert.Null(ReglasSuperAdmin.MotivoParaNoDarElRol("a@galeria.test", false, 2, null));
        Assert.Contains("máximo", ReglasSuperAdmin.MotivoParaNoDarElRol("a@galeria.test", false, 3, null));
    }

    [Fact]
    public void QuienYaEsSuperAdmin_NoSumaUnoMas()
        => Assert.Null(ReglasSuperAdmin.MotivoParaNoDarElRol("a@galeria.test", true, 3, null));

    [Fact]
    public void ConListaAutorizada_SoloEsosCorreos()
    {
        string[] permitidos = ["uno@galeria.test", "dos@galeria.test"];

        Assert.Null(ReglasSuperAdmin.MotivoParaNoDarElRol("UNO@galeria.test", false, 1, permitidos));
        Assert.Contains("lista", ReglasSuperAdmin.MotivoParaNoDarElRol("otro@galeria.test", false, 1, permitidos));
        Assert.Null(ReglasSuperAdmin.MotivoParaNoDarElRol("otro@galeria.test", false, 1, []));
    }
}
