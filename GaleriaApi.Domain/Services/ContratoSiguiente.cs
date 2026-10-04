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

    /// <summary>Fechas que acepta un contrato: fuera de esto es un error de tipeo (y cerca del año 9999 desborda el fin).</summary>
    public static readonly DateTime FechaMinima = new(1900, 1, 1);

    public static readonly DateTime FechaMaxima = new(2100, 12, 31);

    /// <summary>
    /// Cuánto puede separarse el fin escrito del que da el plazo (inicio + meses): el fin se escribe como el último día
    /// (01/01–31/12, un día) o como el mismo día (15/01–15/01), y un mes corto mueve hasta tres (31/01 + 1 mes = 28/02).
    /// Con 31 días pasaba un mes de más o de menos (B-43); los 22 contratos con plazo y fechas de dev y QA están a 3 o menos.
    /// </summary>
    public const int DiasDeHolguraDelPlazo = 3;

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
        // Un inicio cerca del año 9999 (dato roto) desbordaba la suma de meses y trababa las consultas de la tienda (B-07).
        if (inicio is { } desde && meses is >= MesesMinimos and <= MesesCreibles && desde.Year < 9000)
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

    /// <summary>
    /// Fechas y plazo de un contrato que se guarda: dentro de 1900–2100, el fin no antes del inicio y, con las dos
    /// fechas y un plazo, que el plazo calce con ellas (a <see cref="DiasDeHolguraDelPlazo"/> días de inicio + meses).
    /// Un plazo más largo que las fechas dejaba meses sin cuota y corría el contrato siguiente y la adenda (B-37).
    /// Devuelve el motivo para el usuario, o null si está bien.
    /// </summary>
    public static string? MotivoFechasInvalidas(DateTime? inicio, DateTime? fin, decimal? meses)
    {
        // Un plazo con decimales o fuera de rango se saltaba la regla (y el primer día libre usaba sus meses enteros): 24,5
        // meses con fechas de 12 se guardaba (B-42). Vacío o 0 es «sin plazo».
        if (meses is { } plazo && (plazo < 0 || plazo > MesesCreibles || plazo != decimal.Truncate(plazo)))
        {
            return $"El N° de meses tiene que ser un número entero de 1 a {MesesCreibles} (o vacío si el contrato no tiene plazo).";
        }

        if (inicio is { } i && (i.Date < FechaMinima || i.Date > FechaMaxima))
        {
            return $"La fecha de inicio ({i:dd/MM/yyyy}) no es válida: tiene que estar entre {FechaMinima.Year} y {FechaMaxima.Year}.";
        }

        if (fin is { } f && (f.Date < FechaMinima || f.Date > FechaMaxima))
        {
            return $"La fecha de fin ({f:dd/MM/yyyy}) no es válida: tiene que estar entre {FechaMinima.Year} y {FechaMaxima.Year}.";
        }

        if (inicio is not { } desde || fin is not { } hasta)
        {
            return null;
        }

        if (hasta.Date < desde.Date)
        {
            return $"La fecha de fin ({hasta:dd/MM/yyyy}) es anterior a la de inicio ({desde:dd/MM/yyyy}).";
        }

        if (meses is not { } m || m < MesesMinimos)
        {
            return null;
        }

        var porPlazo = desde.Date.AddMonths((int)m);
        if (Math.Abs((hasta.Date - porPlazo).TotalDays) <= DiasDeHolguraDelPlazo)
        {
            return null;
        }

        // Meses que cubren las fechas, contando el fin como día incluido (01/01/2026–30/06/2027 = 18).
        var libre = hasta.Date.AddDays(1);
        var mesesDeLasFechas = (libre.Year - desde.Year) * 12 + libre.Month - desde.Month;
        return $"El plazo de {(int)m} mes(es) no calza con las fechas del contrato ({desde:dd/MM/yyyy} – {hasta:dd/MM/yyyy}, " +
               $"unos {mesesDeLasFechas} mes(es)): corrija la fecha de fin o el plazo. Para sumar meses a un contrato vigente " +
               "use «Ampliar o renovar» → «Ampliar este contrato (adenda)».";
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

        if (inicioCuotas > FechaMaxima)
        {
            throw new ArgumentException($"La fecha de fin del contrato ({inicioCuotas:dd/MM/yyyy}) no es válida: corríjala antes de ampliarlo.");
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
