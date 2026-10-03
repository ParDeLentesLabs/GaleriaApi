namespace GaleriaApi.Domain.Services;

/// <summary>
/// Reglas del contrato que sigue al vigente de una tienda y de la ampliación de plazo (adenda).
/// <para>Una tienda puede tener un segundo contrato firmado por adelantado: empieza cuando termina el vigente
/// (nunca antes, para no cobrar dos veces los mismos meses) y queda <see cref="Futuro"/> hasta su fecha de inicio.
/// Ese día pasa a ACTUAL y el anterior a VENCIDO. Si empieza hoy o antes, entra ACTUAL de una vez y el anterior
/// queda VENCIDO, como la renovación de FoxPro. En una tienda libre pasa lo mismo: un contrato que empieza después
/// de hoy espera como FUTURO, para que la generación del mes no le cobre antes de empezar.</para>
/// <para>«Cuando termina» se cuenta por las cuotas (<see cref="FinExclusivo"/>): con un fin escrito como el último
/// día (01/01–31/12) lo siguiente empieza el 01/01, no el 31/12.</para>
/// </summary>
public static class ContratoSiguiente
{
    /// <summary>Situación de un contrato firmado que todavía no empieza.</summary>
    public const string Futuro = "FUTURO";

    public const string Actual = "ACTUAL";
    public const int MesesMinimos = 1;
    public const int MesesMaximos = 120;

    /// <summary>Plazo más largo que se toma en cuenta al leer contratos guardados: más que eso es un dato roto.</summary>
    public const int MesesCreibles = 1200;

    /// <summary>Situación con la que nace el contrato siguiente y si cierra (VENCIDO) al que sigue.</summary>
    public static (string Situacion, bool CierraAnterior) EstadoAlCrear(DateTime inicioNuevo, DateTime hoyLima)
        => inicioNuevo.Date > hoyLima.Date ? (Futuro, false) : (Actual, true);

    /// <summary>
    /// Desde qué día puede empezar lo que sigue al contrato (su adenda o el contrato siguiente): el mes siguiente a
    /// su última cuota. Las cuotas salen del inicio y del plazo (<c>inicio + meses</c>), pero el fin a veces se escribe
    /// como el último día (01/01–31/12) y a veces como el mismo día del mes (15/01–15/01); se toma el mayor de los
    /// dos para no repetir el último mes. Sin inicio o sin un plazo creíble, el fin tal cual.
    /// </summary>
    public static DateTime? FinExclusivo(DateTime? inicio, int meses, DateTime? fin)
    {
        if (inicio is { } desde && meses is >= MesesMinimos and <= MesesCreibles)
        {
            var porPlazo = desde.Date.AddMonths(meses);
            return fin is { } f && f.Date > porPlazo ? f.Date : porPlazo;
        }

        return fin?.Date;
    }

    /// <summary>
    /// El contrato siguiente no puede empezar antes de que termine el vigente: esos meses ya tienen cuota en el
    /// vigente y se cobrarían dos veces. Devuelve el motivo para el usuario, o null si está bien.
    /// </summary>
    public static string? MotivoSuperposicion(string tienda, DateTime? finVigente, DateTime inicioNuevo)
        => MotivoSuperposicion(tienda, finVigente, finVigente, inicioNuevo);

    /// <summary>
    /// Igual, con el primer día libre del vigente (<paramref name="inicioMinimo"/>, de <see cref="FinExclusivo"/>):
    /// el vigente del 01/01 al 31/12 deja empezar al siguiente el 01/01, no el 31/12.
    /// </summary>
    public static string? MotivoSuperposicion(string tienda, DateTime? finVigente, DateTime? inicioMinimo, DateTime inicioNuevo)
    {
        if ((inicioMinimo ?? finVigente) is not { } minimo || inicioNuevo.Date >= minimo.Date)
        {
            return null;
        }

        var hasta = finVigente ?? minimo;
        var desde = hasta.Date == minimo.Date ? "ese día" : $"el {minimo:dd/MM/yyyy}";
        return $"La tienda {tienda} tiene un contrato vigente hasta el {hasta:dd/MM/yyyy}: el contrato nuevo tiene que empezar " +
               $"{desde} o después (eligió el {inicioNuevo:dd/MM/yyyy}). Para sumar meses al contrato vigente use «Ampliar o renovar» → «Ampliar este contrato (adenda)».";
    }

    /// <summary>Ampliación sin la fecha de inicio del contrato: las cuotas nuevas empiezan en su fin.</summary>
    /// <exception cref="ArgumentException">Sin fecha de fin o fuera de 1 a 120 meses.</exception>
    public static (DateTime FinAnterior, DateTime FinNuevo, int MesesTotal) Ampliar(DateTime? fin, int mesesActuales, int mesesAgregados)
    {
        var plazo = Ampliar(null, fin, mesesActuales, mesesAgregados);
        return (plazo.FinAnterior, plazo.FinNuevo, plazo.MesesTotal);
    }

    /// <summary>
    /// Ampliación de plazo con adenda: el mismo contrato suma <paramref name="mesesAgregados"/> meses. Las cuotas nuevas
    /// empiezan en <see cref="FinExclusivo"/> (el mes siguiente a la última cuota) y el fin que se ve conserva cómo
    /// estaba escrito: 31/12 + 6 meses = 30/06 y otros 6 = 31/12; 15/01 + 6 meses = 15/07.
    /// </summary>
    /// <exception cref="ArgumentException">Sin fecha de fin (ni inicio con plazo) o fuera de 1 a 120 meses.</exception>
    public static AmpliacionDePlazo Ampliar(DateTime? inicio, DateTime? fin, int mesesActuales, int mesesAgregados)
    {
        if (mesesAgregados < MesesMinimos || mesesAgregados > MesesMaximos)
        {
            throw new ArgumentException($"Indique cuántos meses se amplía el contrato: entre {MesesMinimos} y {MesesMaximos}.");
        }

        var meses = Math.Max(0, mesesActuales);
        if (FinExclusivo(inicio, meses, fin) is not { } inicioCuotas)
        {
            throw new ArgumentException("El contrato no tiene fecha de fin: corríjala antes de ampliarlo.");
        }

        var finAnterior = fin?.Date ?? inicioCuotas;
        var finCuotas = inicioCuotas.AddMonths(mesesAgregados);

        // El fin nuevo queda a la misma distancia de las cuotas que el anterior (un día antes con «último día»). Con más
        // de un mes de diferencia el dato está roto y el fin se alinea con las cuotas.
        var desfase = (inicioCuotas - finAnterior).Days;
        var finNuevo = desfase is > 0 and <= 31 ? finCuotas.AddDays(-desfase) : finCuotas;
        return new AmpliacionDePlazo(finAnterior, finNuevo, meses + mesesAgregados, inicioCuotas);
    }
}

/// <summary>
/// Fechas de una ampliación de plazo: el fin anterior y el nuevo como se ven en el contrato, el plazo total y desde
/// cuándo van las cuotas de los meses agregados.
/// </summary>
public readonly record struct AmpliacionDePlazo(DateTime FinAnterior, DateTime FinNuevo, int MesesTotal, DateTime InicioCuotas);

/// <summary>
/// El cambio dejaría en una tienda dos contratos que se cruzan o dos vigentes a la vez (o otra persona está guardando un
/// contrato de la misma tienda). La API responde 409 con el mensaje.
/// </summary>
public sealed class ContratoEnConflictoException(string message) : InvalidOperationException(message);
