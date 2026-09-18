namespace GaleriaApi.Domain.Services;

/// <summary>
/// Reglas del cobro que FoxPro aplicaba en Cobranzas (<c>ingresos.scx</c>).
/// </summary>
public static class ReglasCobro
{
    /// <summary>
    /// Fecha del recibo. Sin fecha pedida es hoy en Lima. Otro día solo lo registran el
    /// SuperAdmin y el administrador de galería (en FoxPro, todos menos el nivel 2), y nunca
    /// un día futuro.
    /// </summary>
    public static DateTime ResolverFecha(DateTime? pedida, DateTime hoy, bool puedeElegir)
    {
        if (pedida is null) return hoy.Date;

        var fecha = pedida.Value.Date;
        if (fecha == hoy.Date) return fecha;
        if (fecha > hoy.Date)
            throw new ArgumentException("La fecha del cobro no puede ser posterior a hoy.");
        if (!puedeElegir)
            throw new ArgumentException("Solo un administrador puede registrar un cobro con otra fecha.");
        return fecha;
    }

    /// <summary>
    /// Cobro mayor que la deuda. FoxPro lo rechazaba («El monto ingresado es mayor al
    /// SALDO») siempre que hubiera saldo; con el saldo en cero solo lo aceptaba si el cajero
    /// marcaba la casilla a propósito (un adelanto), y el recibo quedaba marcado «Neg».
    /// </summary>
    /// <returns>«Neg» para un adelanto aceptado; <c>null</c> si el monto cabe en la deuda.</returns>
    public static string? EvaluarExceso(decimal monto, decimal deuda, bool aceptarSinSaldo, string simbolo)
    {
        const decimal tolerancia = DistribucionPagoCuotas.Tolerancia;
        if (monto - deuda <= tolerancia) return null;

        if (deuda > tolerancia)
            throw new InvalidOperationException(
                $"El monto ({simbolo} {monto:N2}) es mayor que el saldo pendiente ({simbolo} {deuda:N2}).");

        if (!aceptarSinSaldo)
            throw new InvalidOperationException(
                "La tienda no tiene saldo pendiente. Para registrar un adelanto marque «Aceptar pago sin saldo».");

        return "Neg";
    }
}
