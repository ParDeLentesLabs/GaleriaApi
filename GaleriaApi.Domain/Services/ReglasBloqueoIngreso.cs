namespace GaleriaApi.Domain.Services;

/// <summary>
/// Lo que la cuenta recuerda de sus intentos de ingreso fallidos (columnas de dbo.Usuario).
/// </summary>
/// <param name="Intentos">Fallos de la ronda en curso (0 a 4: al quinto la ronda termina).</param>
/// <param name="BloqueadoHasta">Si no es nulo y es futuro, la cuenta está bloqueada unos minutos.</param>
/// <param name="Rondas">Cuántas rondas de 5 fallos seguidos lleva sin haber ingresado bien en el medio.</param>
/// <param name="CuentaBloqueada">Bloqueo total: solo un SuperAdmin la desbloquea.</param>
/// <param name="UltimoFallo">Cuándo falló por última vez (para no acumular fallos de hace meses).</param>
public sealed record EstadoBloqueo(
    int Intentos,
    DateTimeOffset? BloqueadoHasta,
    int Rondas,
    bool CuentaBloqueada,
    DateTimeOffset? UltimoFallo)
{
    public static EstadoBloqueo Limpio { get; } = new(0, null, 0, false, null);

    public bool HayAlgoQueReiniciar => Intentos != 0 || BloqueadoHasta is not null || Rondas != 0 || CuentaBloqueada;
}

public enum ResultadoFallo
{
    /// <summary>Un fallo más, todavía dentro de los intentos permitidos.</summary>
    Fallo,

    /// <summary>Se completó la primera ronda de fallos: la cuenta queda bloqueada unos minutos.</summary>
    BloqueoTemporal,

    /// <summary>Se completó la segunda ronda: la cuenta queda bloqueada hasta que un SuperAdmin la desbloquee.</summary>
    CuentaBloqueada,
}

/// <summary>
/// Reglas del bloqueo por intentos fallidos (S-09): 5 contraseñas incorrectas seguidas bloquean la cuenta 5 minutos;
/// si al volver fallan otras 5, la cuenta queda bloqueada hasta que un SuperAdmin la desbloquee y se le avisa. Un ingreso
/// correcto lo reinicia todo. Los fallos se cuentan dentro de una ventana de 24 horas: unos cuantos errores de tipeo
/// repartidos en meses no llevan a nadie al bloqueo. Todo es función pura: el servicio solo guarda lo que ella devuelve.
/// </summary>
public static class ReglasBloqueoIngreso
{
    public const int MaximoIntentos = 5;
    public const int MinutosDeBloqueo = 5;

    /// <summary>La segunda ronda de fallos seguidos bloquea la cuenta.</summary>
    public const int RondasAntesDeBloquearLaCuenta = 2;

    /// <summary>Desde el fallo número 3 se le dice a la persona cuántos intentos le quedan.</summary>
    public const int AvisarDesdeElIntento = 3;

    public static readonly TimeSpan VentanaDeConteo = TimeSpan.FromHours(24);

    public const string MensajeCuentaBloqueada =
        "La cuenta está bloqueada por intentos fallidos. Avise a la administración (SuperAdmin) para que la desbloquee.";

    public static bool EstaBloqueadaPorTiempo(EstadoBloqueo estado, DateTimeOffset ahora)
        => estado.BloqueadoHasta is { } hasta && hasta > ahora;

    /// <summary>Anota un fallo y dice qué pasó con la cuenta.</summary>
    public static (EstadoBloqueo Nuevo, ResultadoFallo Resultado) RegistrarFallo(EstadoBloqueo estado, DateTimeOffset ahora)
    {
        if (estado.CuentaBloqueada) return (estado, ResultadoFallo.CuentaBloqueada);

        // Fallos de hace más de un día no suman: se empieza de cero.
        var actual = estado.UltimoFallo is { } ultimo && ahora - ultimo > VentanaDeConteo
            ? estado with { Intentos = 0, Rondas = 0, BloqueadoHasta = null }
            : estado;

        var intentos = actual.Intentos + 1;
        if (intentos < MaximoIntentos)
        {
            return (actual with { Intentos = intentos, UltimoFallo = ahora }, ResultadoFallo.Fallo);
        }

        var rondas = actual.Rondas + 1;
        if (rondas >= RondasAntesDeBloquearLaCuenta)
        {
            return (actual with { Intentos = 0, Rondas = rondas, BloqueadoHasta = null, CuentaBloqueada = true, UltimoFallo = ahora },
                ResultadoFallo.CuentaBloqueada);
        }

        return (actual with
        {
            Intentos = 0,
            Rondas = rondas,
            BloqueadoHasta = ahora.AddMinutes(MinutosDeBloqueo),
            UltimoFallo = ahora,
        }, ResultadoFallo.BloqueoTemporal);
    }

    public static int IntentosRestantes(EstadoBloqueo estado) => Math.Max(0, MaximoIntentos - estado.Intentos);

    /// <summary>Lo que lee la persona mientras la cuenta está bloqueada unos minutos.</summary>
    public static string MensajeBloqueoTemporal(EstadoBloqueo estado, DateTimeOffset ahora)
    {
        var minutos = estado.BloqueadoHasta is { } hasta
            ? Math.Max(1, (int)Math.Ceiling((hasta - ahora).TotalMinutes))
            : MinutosDeBloqueo;
        return $"La cuenta está bloqueada por intentos fallidos. Vuelva a intentarlo en {minutos} minuto{(minutos == 1 ? string.Empty : "s")}.";
    }

    /// <summary>
    /// El texto que acompaña a un fallo. Los dos primeros no dicen nada (la pantalla pone el genérico); desde el tercero
    /// avisan cuántos intentos quedan y qué pasa al agotarlos.
    /// </summary>
    public static string? MensajeDeFallo(EstadoBloqueo nuevo, ResultadoFallo resultado) => resultado switch
    {
        ResultadoFallo.BloqueoTemporal =>
            $"Contraseña incorrecta {MaximoIntentos} veces seguidas: la cuenta queda bloqueada {MinutosDeBloqueo} minutos. "
            + $"Si después vuelve a fallar {MaximoIntentos} veces, solo la administración podrá desbloquearla.",
        ResultadoFallo.CuentaBloqueada =>
            "Contraseña incorrecta otra vez: la cuenta quedó bloqueada y se avisó a la administración (SuperAdmin) para que la desbloquee.",
        _ when nuevo.Intentos >= AvisarDesdeElIntento =>
            $"Usuario o contraseña incorrectos. Le quedan {IntentosRestantes(nuevo)} intento{(IntentosRestantes(nuevo) == 1 ? string.Empty : "s")} antes de "
            + (nuevo.Rondas >= RondasAntesDeBloquearLaCuenta - 1
                ? "que la cuenta quede bloqueada hasta que la administración la desbloquee."
                : $"un bloqueo de {MinutosDeBloqueo} minutos."),
        _ => null,
    };
}
