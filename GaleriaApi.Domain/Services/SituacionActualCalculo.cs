namespace GaleriaApi.Domain.Services;

/// <summary>Plazo y precio del contrato: lo que manda cuando el contrato no tiene cuotas.</summary>
public sealed record ContratoSituacion(
    DateTime? FechaInicio,
    DateTime? FechaFin,
    int Meses,
    decimal Mensual);

/// <summary>Una cuota de alquiler del contrato con lo que ya se le pagó.</summary>
/// <param name="Vence">
/// Día en que vence. El alquiler se paga por adelantado (ARTICULO TERCERO del contrato): la cuota
/// vence el primer día de su mes, que es lo que la web graba en FechaVen1.
/// </param>
public sealed record CuotaSituacion(
    int? Mes,
    int? Anno,
    DateTime? Vence,
    DateTime? Desde,
    DateTime? Hasta,
    decimal Importe,
    decimal Pagado,
    bool Cancelada);

/// <summary>La situación de un contrato a una fecha: lo mismo que FoxPro recalculaba al abrir la pantalla.</summary>
public sealed record ResultadoSituacion
{
    /// <summary>CUOTAS si sale de las cuotas del contrato; CONTRATO si no tiene cuotas (meses × mensual).</summary>
    public string Origen { get; init; } = SituacionActualCalculo.OrigenCuotas;
    public int Cuotas { get; init; }
    public int CuotasVencidas { get; init; }
    public decimal Total { get; init; }
    public decimal ACuenta { get; init; }
    public decimal Saldo { get; init; }
    /// <summary>SALDO o CANCELADO, como FoxPro.</summary>
    public string Estado { get; init; } = SituacionActualCalculo.Cancelado;
    /// <summary>Meses pagados.</summary>
    public decimal R1 { get; init; }
    /// <summary>Meses que faltan pagar.</summary>
    public decimal R2 { get; init; }
    /// <summary>Meses vencidos sin pagar.</summary>
    public decimal R3 { get; init; }
    /// <summary>Lo vencido sin pagar, en la moneda del contrato («Saldos R3»).</summary>
    public decimal SaldoVencido { get; init; }
    /// <summary>Mes de la cuota que corre este mes; si no hay, los meses del contrato (FoxPro «periodo»).</summary>
    public int Periodo { get; init; }
    /// <summary>Fin del período que corre hoy (FoxPro «vcto»).</summary>
    public DateTime? Vencimiento { get; init; }
    /// <summary>Vencimiento de la cuota impaga más antigua.</summary>
    public DateTime? ProximoVencimiento { get; init; }
}

/// <summary>
/// Situación Actual del alquiler de un contrato. FoxPro (padron.Form1.Init) la recalculaba cada vez
/// que se abría la pantalla con la fecha del día; la web la guardaba en dbo.SituacionActual y casi
/// nunca la actualizaba, así que R3 no subía con los meses y un contrato pagado seguía en SALDO.
/// <para>· Con cuotas (decisión del 18/09/2026): total = cuotas del contrato, a cuenta = lo pagado a
/// ellas, R1 = meses pagados (una cuota a medias cuenta la parte pagada), R3 = cuotas vencidas sin
/// pagar y Saldos R3 = lo que falta de esas cuotas.</para>
/// <para>· Sin cuotas (contratos antiguos): como FoxPro, total = meses × mensual, a cuenta = recibos
/// de alquiler del contrato, R1 = a cuenta × meses ÷ total y R3 = meses ya empezados − R1.</para>
/// <para>Un contrato sin saldo queda CANCELADO con R3 en cero, igual que FoxPro.</para>
/// </summary>
public static class SituacionActualCalculo
{
    public const string Saldo = "SALDO";
    public const string Cancelado = "CANCELADO";
    public const string OrigenCuotas = "CUOTAS";
    public const string OrigenContrato = "CONTRATO";

    private const decimal Tolerancia = DistribucionPagoCuotas.Tolerancia;

    /// <param name="pagosContrato">Recibos de alquiler del contrato, en su moneda. Solo cuenta si no hay cuotas.</param>
    public static ResultadoSituacion Calcular(
        ContratoSituacion contrato,
        IReadOnlyList<CuotaSituacion> cuotas,
        decimal pagosContrato,
        DateTime hoy)
    {
        var dia = hoy.Date;
        var resultado = cuotas.Count > 0
            ? PorCuotas(contrato, cuotas, dia)
            : PorContrato(contrato, pagosContrato, dia);

        return resultado.Saldo > Tolerancia
            ? resultado with { Estado = Saldo }
            : resultado with { Estado = Cancelado, R3 = 0m, SaldoVencido = 0m, CuotasVencidas = 0 };
    }

    private static ResultadoSituacion PorCuotas(ContratoSituacion contrato, IReadOnlyList<CuotaSituacion> cuotas, DateTime hoy)
    {
        decimal total = 0m, aCuenta = 0m, r1 = 0m, r3 = 0m, vencido = 0m;
        var vencidas = 0;
        DateTime? proximo = null;

        foreach (var c in cuotas)
        {
            var importe = Math.Max(0m, c.Importe);
            var pagado = c.Cancelada ? importe : Math.Clamp(c.Pagado, 0m, importe);
            var saldo = importe - pagado;

            total += importe;
            aCuenta += pagado;
            r1 += importe > 0m ? pagado / importe : 1m;

            if (saldo <= Tolerancia)
            {
                continue;
            }

            var vence = (c.Vence ?? c.Desde)?.Date;
            if (vence is null)
            {
                continue;
            }

            if (vence.Value < hoy)
            {
                vencidas++;
                vencido += saldo;
                r3 += saldo / importe;
            }

            if (proximo is null || vence.Value < proximo.Value)
            {
                proximo = vence.Value;
            }
        }

        var actual = cuotas.FirstOrDefault(c =>
            c.Desde is not null && c.Hasta is not null && c.Desde.Value.Date <= hoy && hoy < c.Hasta.Value.Date);
        var delMes = cuotas.FirstOrDefault(c =>
            c.Desde is not null && c.Desde.Value.Year == hoy.Year && c.Desde.Value.Month == hoy.Month);

        return new ResultadoSituacion
        {
            Origen = OrigenCuotas,
            Cuotas = cuotas.Count,
            CuotasVencidas = vencidas,
            Total = Math.Round(total, 2),
            ACuenta = Math.Round(aCuenta, 2),
            Saldo = Math.Round(total - aCuenta, 2),
            R1 = Math.Round(r1, 2),
            R2 = Math.Round(cuotas.Count - r1, 2),
            R3 = Math.Round(r3, 2),
            SaldoVencido = Math.Round(vencido, 2),
            Periodo = delMes?.Mes ?? delMes?.Desde?.Month ?? contrato.Meses,
            Vencimiento = actual?.Hasta?.Date ?? FinDelPeriodoSinCuotaActual(cuotas, hoy),
            ProximoVencimiento = proximo,
        };
    }

    /// <summary>Hoy no cae dentro de ninguna cuota: el fin de la última ya pasada o, si todas son futuras, el de la primera.</summary>
    private static DateTime? FinDelPeriodoSinCuotaActual(IReadOnlyList<CuotaSituacion> cuotas, DateTime hoy)
    {
        var conFin = cuotas.Where(c => c.Hasta is not null).ToList();
        if (conFin.Count == 0)
        {
            return null;
        }

        var pasadas = conFin.Where(c => c.Hasta!.Value.Date <= hoy).ToList();
        return pasadas.Count > 0
            ? pasadas.Max(c => c.Hasta!.Value.Date)
            : conFin.Min(c => c.Hasta!.Value.Date);
    }

    private static ResultadoSituacion PorContrato(ContratoSituacion contrato, decimal pagos, DateTime hoy)
    {
        var meses = Math.Max(0, contrato.Meses);
        var mensual = Math.Max(0m, contrato.Mensual);
        var total = meses * mensual;
        var saldo = total - pagos;
        var r1 = total > 0m ? pagos * meses / total : 0m;
        var empezados = MesesEmpezados(contrato.FechaInicio, meses, hoy);
        var r3 = Math.Max(0m, empezados - r1);
        var vencido = Math.Min(Math.Max(0m, saldo), r3 * mensual);

        return new ResultadoSituacion
        {
            Origen = OrigenContrato,
            Cuotas = 0,
            CuotasVencidas = (int)Math.Ceiling(r3),
            Total = Math.Round(total, 2),
            ACuenta = Math.Round(pagos, 2),
            Saldo = Math.Round(saldo, 2),
            R1 = Math.Round(r1, 2),
            R2 = Math.Round(meses - r1, 2),
            R3 = Math.Round(r3, 2),
            SaldoVencido = Math.Round(vencido, 2),
            Periodo = meses,
            Vencimiento = FinDelPeriodoActual(contrato, empezados),
            ProximoVencimiento = ProximoSinCuotas(contrato.FechaInicio, meses, r1),
        };
    }

    /// <summary>
    /// Meses del contrato cuyo período ya empezó antes de hoy. Es el «días ÷ 30 redondeado hacia
    /// arriba» de FoxPro contado con meses de calendario, y nunca más que el plazo: FoxPro seguía
    /// sumando meses después del fin del contrato y cobraba en R3 más de lo que se debía.
    /// </summary>
    public static int MesesEmpezados(DateTime? inicio, int meses, DateTime hoy)
    {
        if (inicio is null || meses <= 0)
        {
            return 0;
        }

        var n = 0;
        while (n < meses && inicio.Value.Date.AddMonths(n) < hoy.Date)
        {
            n++;
        }
        return n;
    }

    private static DateTime? FinDelPeriodoActual(ContratoSituacion contrato, int empezados)
    {
        if (contrato.FechaInicio is null)
        {
            return contrato.FechaFin?.Date;
        }

        var fin = contrato.FechaInicio.Value.Date.AddMonths(Math.Max(1, empezados));
        return contrato.FechaFin is not null && fin > contrato.FechaFin.Value.Date ? contrato.FechaFin.Value.Date : fin;
    }

    /// <summary>Sin cuotas: vence el primer mes que los pagos todavía no cubren.</summary>
    private static DateTime? ProximoSinCuotas(DateTime? inicio, int meses, decimal r1)
    {
        if (inicio is null || meses <= 0)
        {
            return null;
        }

        var pagados = (int)Math.Floor(r1 + Tolerancia);
        return pagados >= meses ? null : inicio.Value.Date.AddMonths(pagados);
    }
}
