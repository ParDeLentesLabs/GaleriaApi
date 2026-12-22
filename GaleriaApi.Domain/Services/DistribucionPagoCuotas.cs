using GaleriaApi.Domain.Entities;

namespace GaleriaApi.Domain.Services;

/// <summary>Cuota pendiente con lo que ya se le pagó.</summary>
public sealed record CuotaSaldo(int CuotaId, decimal Monto, decimal Pagado)
{
    /// <summary>Lo que falta cobrar de la cuota.</summary>
    public decimal Saldo => Math.Max(0m, Monto - Pagado);
}

/// <summary>Importe que un cobro aplica a una cuota y el saldo que le queda después.</summary>
public sealed record AplicacionCuota(int CuotaId, decimal Monto, decimal SaldoQueda);

/// <summary>
/// Reparte el importe de un cobro entre las cuotas pendientes.
/// <para>Se mantiene aparte del repositorio para poder probar la regla sin base de datos:
/// es el corazón de los pagos parciales y de ella dependen el saldo por cuota, el recibo del
/// cliente y el reporte de deudores.</para>
/// </summary>
public static class DistribucionPagoCuotas
{
    /// <summary>Tolerancia de redondeo al comparar importes (medio céntimo).</summary>
    public const decimal Tolerancia = 0.005m;

    /// <summary>
    /// P-01 (10/12/2026): con cuotas marcadas, el monto cobrado tiene que ser igual a lo que se reparte entre ellas. Antes
    /// el resto quedaba en el recibo sin rebajar ninguna cuota (la pantalla decía que amortizaba la deuda más antigua).
    /// </summary>
    public static string MensajeRepartoIncompleto(decimal cobrado, decimal repartido) =>
        $"Está cobrando {cobrado:N2} y repartiendo {repartido:N2} entre las cuotas marcadas: el monto cobrado tiene que ser " +
        "igual a lo repartido. Corrija el monto o lo que va a cada cuota (o no marque cuotas para repartirlo solo de la más antigua a la más nueva).";

    public const string CuotasYaNoPendientes =
        "Una o más cuotas elegidas ya no están pendientes en esta tienda (se cobraron en otro recibo): actualice la pantalla y vuelva a elegirlas.";

    /// <summary>
    /// <para>Con <paramref name="asignaciones"/> respeta el importe que el cajero indicó para cada
    /// cuota, limitado al saldo de esa cuota. Es lo que permite pagar 500 de una cuota de 1000.</para>
    /// <para>Sin asignaciones reparte el importe de la cuota más antigua a la más nueva y deja
    /// parcial la última que alcance.</para>
    /// </summary>
    /// <param name="aceptarSobrante">
    /// Sin «aceptar sobrante» (<c>false</c>) cada importe asignado tiene que caber en el saldo de su cuota y la cuota
    /// tiene que seguir pendiente: antes el exceso quedaba en el recibo sin aplicarse a ninguna cuota (el Estado de
    /// Cuenta lo restaba y Cobranza no) y un cobro repetido grababa otro recibo sin aplicar nada (B-10).
    /// </param>
    /// <exception cref="InvalidOperationException">
    /// Si la suma de los importes asignados supera el monto cobrado o, sin <paramref name="aceptarSobrante"/>, si una
    /// cuota recibe más que su saldo o ya no está pendiente.
    /// </exception>
    public static IReadOnlyList<AplicacionCuota> Distribuir(
        IReadOnlyList<CuotaSaldo> cuotas,
        decimal montoCobrado,
        IReadOnlyList<PagoCuotaAsignacion>? asignaciones = null,
        bool aceptarSobrante = true)
    {
        var resultado = new List<AplicacionCuota>();
        if (montoCobrado <= 0) return resultado;
        if (cuotas is null || cuotas.Count == 0)
        {
            if (!aceptarSobrante && asignaciones is not null && asignaciones.Any(a => a.Monto > 0))
                throw new InvalidOperationException(CuotasYaNoPendientes);
            return resultado;
        }

        // a) Importes indicados por el usuario, uno por cuota.
        if (asignaciones is { Count: > 0 })
        {
            // P-01: lo que se reparte entre las cuotas marcadas tiene que ser el monto cobrado (nada queda suelto).
            var repartido = asignaciones.Where(a => a.Monto > 0).Sum(a => a.Monto);
            if (repartido > 0 && repartido < montoCobrado - Tolerancia)
                throw new InvalidOperationException(MensajeRepartoIncompleto(montoCobrado, repartido));

            var porId = new Dictionary<int, CuotaSaldo>();
            foreach (var c in cuotas) porId[c.CuotaId] = c;

            var acumulado = 0m;
            foreach (var asignacion in asignaciones)
            {
                if (asignacion.Monto <= 0) continue;
                if (!porId.TryGetValue(asignacion.CuotaId, out var cuota))
                {
                    if (!aceptarSobrante) throw new InvalidOperationException(CuotasYaNoPendientes);
                    continue;
                }

                if (!aceptarSobrante && asignacion.Monto > cuota.Saldo + Tolerancia)
                    throw new InvalidOperationException(
                        $"Una cuota recibe {asignacion.Monto:N2} y su saldo es {cuota.Saldo:N2}: el importe de cada cuota no puede pasar su saldo.");

                var aplicar = Math.Min(asignacion.Monto, cuota.Saldo);
                if (aplicar <= 0) continue;

                if (acumulado + aplicar > montoCobrado + Tolerancia)
                    throw new InvalidOperationException(
                        "La suma de los importes asignados a las cuotas supera el monto del pago.");

                acumulado += aplicar;
                resultado.Add(new AplicacionCuota(cuota.CuotaId, aplicar, cuota.Saldo - aplicar));
            }
            return resultado;
        }

        // b) Reparto automático: de la cuota más antigua a la más nueva.
        var restante = montoCobrado;
        foreach (var cuota in cuotas)
        {
            if (restante <= Tolerancia) break;
            var aplicar = Math.Min(restante, cuota.Saldo);
            if (aplicar <= 0) continue;
            restante -= aplicar;
            resultado.Add(new AplicacionCuota(cuota.CuotaId, aplicar, cuota.Saldo - aplicar));
        }
        return resultado;
    }
}
