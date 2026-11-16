using System.Globalization;
using GaleriaApi.Domain.Entities;

namespace GaleriaApi.Domain.Services;

/// <summary>
/// Qué pasa al anular un recibo (de cobranza o egreso de caja) y cómo se dice en palabras de mostrador. Anular no borra: el
/// recibo queda marcado, su número no se reutiliza, las cuotas que había pagado vuelven a deberse y la caja de su día deja de
/// contarlo. Cada anulación deja quién, cuándo y por qué. Son reglas puras: se prueban sin base.
/// </summary>
public static class ReglasAnulacionRecibo
{
    public const int MotivoMaximo = 400;

    private static readonly string[] Meses = ["Ene", "Feb", "Mar", "Abr", "May", "Jun", "Jul", "Ago", "Set", "Oct", "Nov", "Dic"];

    /// <summary>
    /// El motivo sin espacios de más, o null si no se escribió. El API lo acepta vacío (una pantalla anterior no lo mandaba); la
    /// pantalla de Anulación de Recibos lo exige.
    /// </summary>
    public static string? NormalizarMotivo(string? motivo)
    {
        var limpio = (motivo ?? string.Empty).Trim();
        if (limpio.Length == 0)
        {
            return null;
        }

        if (limpio.Length > MotivoMaximo)
        {
            throw new ArgumentException($"El motivo no puede pasar de {MotivoMaximo} caracteres.");
        }

        return limpio;
    }

    /// <param name="hoy">El día de hoy en Lima: sirve para decir «la caja de hoy» y para avisar de un recibo de otro día.</param>
    public static EvaluacionAnulacion Evaluar(ResumenAnulacionRecibo r, DateTime hoy)
    {
        if (r.YaAnulado)
        {
            var cuando = r.FechaAnulacion is { } fa ? $" el {Dia(fa)}" : string.Empty;
            return new EvaluacionAnulacion
            {
                PuedeAnular = false,
                Impedimentos = [$"El recibo {r.Recibo} ya está anulado{cuando}."],
                Efectos = [],
            };
        }

        return new EvaluacionAnulacion
        {
            PuedeAnular = true,
            Impedimentos = [],
            Efectos = string.Equals(r.Op, "EC", StringComparison.OrdinalIgnoreCase) ? EfectosEgreso(r, hoy) : EfectosCobro(r, hoy),
        };
    }

    private static List<string> EfectosCobro(ResumenAnulacionRecibo r, DateTime hoy)
    {
        var efectos = new List<string>
        {
            $"El recibo {r.Recibo} ({Concepto(r)}, {Importe(r.Monto, r.Moneda)}) queda ANULADO: no se borra, sigue en el historial y su número no se vuelve a usar.",
        };

        if (r.Cuotas.Count > 0)
        {
            var detalle = r.Cuotas.Select(c =>
            {
                var texto = $"{EtiquetaPeriodo(c.Mes, c.Anno)} {Importe(c.Aplicado, c.Moneda)}";
                return c.OtrosPagos > 0m
                    ? $"{texto} (conserva {Importe(c.OtrosPagos, c.Moneda)} pagados con otros recibos)"
                    : texto;
            });
            efectos.Add(
                $"Se deshace el pago de {Plural(r.Cuotas.Count, "cuota", "cuotas")}: {string.Join("; ", detalle)}. " +
                "Vuelven a la lista de Cobranza como pendientes, con su saldo.");
        }

        var aplicado = r.Cuotas.Sum(c => c.Aplicado);
        var sinCuota = r.Monto - aplicado;
        if (sinCuota > 0.005m)
        {
            efectos.Add(
                r.Cuotas.Count == 0
                    ? $"Este recibo no estaba aplicado a ninguna cuota (adelanto o contrato sin cuotas): {Importe(sinCuota, r.Moneda)} vuelven a la deuda del contrato."
                    : $"{Importe(sinCuota, r.Moneda)} no estaban aplicados a ninguna cuota (adelanto): vuelven a la deuda del contrato.");
        }

        var entroEnSoles = Monedas.EsDolares(r.Moneda) && r.Soles is > 0m;
        var ingreso = entroEnSoles ? Importe(r.Soles!.Value, Monedas.Soles) : Importe(r.Monto, r.Moneda);
        efectos.Add($"La caja {DiaDeCaja(r.Fecha, hoy)} baja en {ingreso}: el recibo anulado deja de contar.");

        if (OtroDia(r.Fecha, hoy))
        {
            efectos.Add("Es un recibo de otro día: si esa caja ya se cerró, avise a quien la controla antes de anular.");
        }

        efectos.Add("Queda registrado quién lo anula, cuándo y por qué (Reportes → Recibos Anulados, y «Ver anulados» en la Cobranza del contrato).");
        efectos.Add("Después se puede volver a cobrar: el recibo nuevo sale con otro número.");
        return efectos;
    }

    private static List<string> EfectosEgreso(ResumenAnulacionRecibo r, DateTime hoy)
    {
        var efectos = new List<string>
        {
            $"El egreso {r.Recibo} ({Importe(r.Monto, r.Moneda)}) queda ANULADO: no se borra, sigue en el registro y su número no se vuelve a usar.",
            $"La caja {DiaDeCaja(r.Fecha, hoy)} sube en {Importe(r.Monto, r.Moneda)}: el egreso anulado deja de contar.",
        };

        if (OtroDia(r.Fecha, hoy))
        {
            efectos.Add("Es un egreso de otro día: si esa caja ya se cerró, avise a quien la controla antes de anular.");
        }

        efectos.Add("Queda registrado quién lo anula, cuándo y por qué (Reportes → Recibos Anulados).");
        return efectos;
    }

    private static string Concepto(ResumenAnulacionRecibo r)
    {
        var grupo = (r.Grupo ?? string.Empty).Trim().ToUpperInvariant();
        return grupo switch
        {
            "ALQUILER" => "alquiler",
            "MANTENIMIENTO" => "mantenimiento",
            "" => "cobro",
            _ => grupo.ToLowerInvariant(),
        };
    }

    private static string DiaDeCaja(DateTime? fecha, DateTime hoy)
        => fecha is null || !OtroDia(fecha, hoy) ? "de hoy" : $"del {Dia(fecha.Value)}";

    private static bool OtroDia(DateTime? fecha, DateTime hoy) => fecha is { } f && f.Date != hoy.Date;

    private static string Dia(DateTime fecha) => fecha.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture);

    /// <summary>«Oct 2026», como se dice en pantalla.</summary>
    public static string EtiquetaPeriodo(int? mes, int? anno)
        => mes is >= 1 and <= 12 && anno is not null ? $"{Meses[mes.Value - 1]} {anno}" : "una cuota sin mes";

    private static readonly string[] MesesCompletos =
    [
        "ENERO", "FEBRERO", "MARZO", "ABRIL", "MAYO", "JUNIO",
        "JULIO", "AGOSTO", "SETIEMBRE", "OCTUBRE", "NOVIEMBRE", "DICIEMBRE",
    ];

    /// <summary>«OCTUBRE 2026», como sale el periodo en los recibos y en «Ver anulados» (y en los reportes de anulaciones).</summary>
    public static string EtiquetaMesCompleto(int mes, int anno)
        => mes is >= 1 and <= 12 ? $"{MesesCompletos[mes - 1]} {anno}" : $"{mes}/{anno}";

    private static string Importe(decimal monto, string? moneda)
        => $"{(Monedas.EsDolares(moneda) ? "US$" : "S/")} {monto.ToString("N2", CultureInfo.InvariantCulture)}";

    private static string Plural(int n, string singular, string plural) => $"{n} {(n == 1 ? singular : plural)}";
}
