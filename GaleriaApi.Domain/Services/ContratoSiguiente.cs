namespace GaleriaApi.Domain.Services;

/// <summary>
/// Reglas del contrato que sigue al vigente de una tienda y de la ampliación de plazo (adenda).
/// <para>Una tienda puede tener un segundo contrato firmado por adelantado: empieza cuando termina el vigente
/// (nunca antes, para no cobrar dos veces los mismos meses) y queda <see cref="Futuro"/> hasta su fecha de inicio.
/// Ese día pasa a ACTUAL y el anterior a VENCIDO. Si empieza hoy o antes, entra ACTUAL de una vez y el anterior
/// queda VENCIDO, como la renovación de FoxPro.</para>
/// </summary>
public static class ContratoSiguiente
{
    /// <summary>Situación de un contrato firmado que todavía no empieza.</summary>
    public const string Futuro = "FUTURO";

    public const string Actual = "ACTUAL";
    public const int MesesMinimos = 1;
    public const int MesesMaximos = 120;

    /// <summary>Situación con la que nace el contrato siguiente y si cierra (VENCIDO) al que sigue.</summary>
    public static (string Situacion, bool CierraAnterior) EstadoAlCrear(DateTime inicioNuevo, DateTime hoyLima)
        => inicioNuevo.Date > hoyLima.Date ? (Futuro, false) : (Actual, true);

    /// <summary>
    /// El contrato siguiente no puede empezar antes de que termine el vigente: esos meses ya tienen cuota en el
    /// vigente y se cobrarían dos veces. Devuelve el motivo para el usuario, o null si está bien.
    /// </summary>
    public static string? MotivoSuperposicion(string tienda, DateTime? finVigente, DateTime inicioNuevo)
    {
        if (finVigente is not { } fin || inicioNuevo.Date >= fin.Date)
        {
            return null;
        }

        return $"La tienda {tienda} tiene un contrato vigente hasta el {fin:dd/MM/yyyy}: el contrato nuevo tiene que empezar " +
               $"ese día o después (eligió el {inicioNuevo:dd/MM/yyyy}). Para sumar meses al contrato vigente use «Ampliar o renovar» → «Ampliar este contrato (adenda)».";
    }

    /// <summary>
    /// Ampliación de plazo con adenda: el mismo contrato suma <paramref name="mesesAgregados"/> meses desde su fin.
    /// Las cuotas nuevas cubren justo esos meses (de <c>FinAnterior</c> a <c>FinNuevo</c>).
    /// </summary>
    /// <exception cref="ArgumentException">Sin fecha de fin o fuera de 1 a 120 meses.</exception>
    public static (DateTime FinAnterior, DateTime FinNuevo, int MesesTotal) Ampliar(DateTime? fin, int mesesActuales, int mesesAgregados)
    {
        if (fin is null)
        {
            throw new ArgumentException("El contrato no tiene fecha de fin: corríjala antes de ampliarlo.");
        }

        if (mesesAgregados < MesesMinimos || mesesAgregados > MesesMaximos)
        {
            throw new ArgumentException($"Indique cuántos meses se amplía el contrato: entre {MesesMinimos} y {MesesMaximos}.");
        }

        var finAnterior = fin.Value.Date;
        return (finAnterior, finAnterior.AddMonths(mesesAgregados), Math.Max(0, mesesActuales) + mesesAgregados);
    }
}

/// <summary>
/// El cambio dejaría en una tienda dos contratos que se cruzan o dos vigentes a la vez (o otra persona está guardando un
/// contrato de la misma tienda). La API responde 409 con el mensaje.
/// </summary>
public sealed class ContratoEnConflictoException(string message) : InvalidOperationException(message);
