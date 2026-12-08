namespace GaleriaApi.Domain.Services;

/// <summary>
/// Cierre de caja (revisión funcional del 07/12/2026, decisión del usuario): la caja de un día la cierra el
/// administrador con «Cerrar caja del día»; si nadie la cierra, se cierra sola a las 00:00 de Lima. Un día cerrado no
/// cambia sin dejar rastro: cobrar con esa fecha, anular uno de sus recibos o egresos, o grabar un egreso con esa fecha
/// lo hace solo la administración (AdminGaleria o SuperAdmin), con un motivo, y queda anotado como «caja reabierta».
/// </summary>
public static class ReglasCierreCaja
{
    public const int MotivoMaximo = 400;

    public static class Codigos
    {
        /// <summary>El día está cerrado y quien lo intenta no es de la administración.</summary>
        public const string SinPermiso = "CAJA_CERRADA";

        /// <summary>El día está cerrado: la administración puede seguir, con un motivo.</summary>
        public const string FaltaMotivo = "CAJA_CERRADA_MOTIVO";
    }

    /// <summary>Cerrada si el día ya pasó (cierre automático a medianoche) o si alguien la cerró antes.</summary>
    public static bool EstaCerrada(DateTime dia, DateTime hoyLima, bool cerradaAMano)
        => dia.Date < hoyLima.Date || cerradaAMano;

    /// <summary>
    /// Qué impide la acción en la caja del día. Null: se puede (abierta, o cerrada con administración y motivo; en ese
    /// caso hay que anotar la reapertura).
    /// </summary>
    public static (string Codigo, string Mensaje)? Impedimento(
        DateTime dia, DateTime hoyLima, bool cerradaAMano, bool esAdministrador, string? motivo, string accion)
    {
        if (!EstaCerrada(dia, hoyLima, cerradaAMano))
            return null;

        var cual = dia.Date == hoyLima.Date ? "de hoy" : $"del {dia:dd/MM/yyyy}";
        if (!esAdministrador)
            return (Codigos.SinPermiso,
                $"La caja {cual} ya está cerrada: {accion} en un día cerrado lo hace la administración (administrador de la galería o SuperAdmin).");

        if (string.IsNullOrWhiteSpace(motivo))
            return (Codigos.FaltaMotivo,
                $"La caja {cual} ya está cerrada. Para {accion} en ese día escriba el motivo: queda anotado como «caja reabierta».");

        return null;
    }

    /// <summary>Motivo limpio para guardar, o error si es demasiado largo.</summary>
    public static string? NormalizarMotivo(string? motivo)
    {
        var limpio = (motivo ?? string.Empty).Trim();
        if (limpio.Length == 0) return null;
        if (limpio.Length > MotivoMaximo)
            throw new ArgumentException($"El motivo no puede pasar de {MotivoMaximo} caracteres.");
        return limpio;
    }
}
