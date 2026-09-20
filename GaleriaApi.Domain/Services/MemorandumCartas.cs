namespace GaleriaApi.Domain.Services;

/// <summary>Un contrato con deuda que va en un memorándum.</summary>
/// <param name="Clave">El inquilino: su ficha, si no su DNI o RUC y, a falta de todo, su nombre.</param>
/// <param name="DeudaVencida">Lo vencido sin pagar: el saldo entero si el contrato ya terminó y lo de R3 si sigue corriendo.</param>
public sealed record ContratoMemo(
    string Clave,
    string Nombre,
    string Tienda,
    int Reg,
    string? Piso,
    DateTime? FechaInicio,
    DateTime? FechaFin,
    string Moneda,
    decimal Total,
    decimal ACuenta,
    decimal Saldo,
    decimal DeudaVencida,
    decimal R3,
    string Estado);

/// <summary>Una carta: un inquilino con los contratos que se le reclaman.</summary>
public sealed record CartaMemo(string Clave, string Nombre, IReadOnlyList<ContratoMemo> Lineas)
{
    public IReadOnlyList<string> Tiendas => Lineas.Select(l => l.Tienda).Distinct(StringComparer.OrdinalIgnoreCase).ToList();

    public decimal TotalSoles => Lineas.Where(l => !Monedas.EsDolares(l.Moneda)).Sum(l => l.DeudaVencida);

    public decimal TotalDolares => Lineas.Where(l => Monedas.EsDolares(l.Moneda)).Sum(l => l.DeudaVencida);
}

/// <summary>
/// A quién se le escribe el memorándum de alquiler (FoxPro memora.Command4.Click + memora.frx).
/// <para>Entran los contratos en SALDO con R3 dentro del rango, y se agrupan por inquilino: una carta
/// por inquilino con cada contrato y el TOTAL de lo vencido. Con «incluye y agrupa saldos de
/// contratos vencidos» se suman los demás contratos con saldo de esas tiendas, aunque su R3 esté
/// fuera del rango (típicamente el contrato anterior a una renovación).</para>
/// <para>FoxPro ponía como deuda vencida el saldo entero de los contratos anteriores y R3 × mensual
/// del último; con la Situación Actual calculada eso es lo vencido de cada contrato, sin depender
/// del orden de las filas.</para>
/// </summary>
public static class MemorandumCartas
{
    private const decimal Tolerancia = DistribucionPagoCuotas.Tolerancia;

    public static IReadOnlyList<CartaMemo> Alquiler(
        IReadOnlyList<ContratoMemo> contratos,
        decimal r3Desde,
        decimal r3Hasta,
        bool agruparTienda)
    {
        var conSaldo = contratos
            .Where(c => string.Equals(c.Estado, SituacionActualCalculo.Saldo, StringComparison.OrdinalIgnoreCase))
            .ToList();
        var elegidos = conSaldo.Where(c => c.R3 >= r3Desde && c.R3 <= r3Hasta).ToList();

        IEnumerable<ContratoMemo> lineas = elegidos;
        if (agruparTienda)
        {
            var tiendas = elegidos.Select(c => c.Tienda.Trim()).ToHashSet(StringComparer.OrdinalIgnoreCase);
            lineas = conSaldo.Where(c => tiendas.Contains(c.Tienda.Trim()));
        }

        return lineas
            .GroupBy(c => c.Clave)
            .Select(g => new CartaMemo(
                g.Key,
                g.First().Nombre,
                g.OrderBy(c => c.FechaInicio ?? DateTime.MaxValue).ThenBy(c => c.Reg).ToList()))
            // Una carta que no reclama nada vencido no es un memorándum de deuda.
            .Where(c => c.TotalSoles > Tolerancia || c.TotalDolares > Tolerancia)
            .OrderBy(c => c.Nombre, StringComparer.OrdinalIgnoreCase)
            .ThenBy(c => c.Clave)
            .ToList();
    }

    /// <summary>
    /// La clave del inquilino con la que se agrupan sus contratos. Primero el documento: la mayoría de
    /// los contratos no está enlazada a una ficha de inquilino, pero sí tiene DNI o RUC.
    /// </summary>
    public static string ClaveInquilino(int? inquilinoId, string? dni, string? ruc, string? nombre)
    {
        var doc = (dni ?? string.Empty).Trim();
        if (doc.Length > 0)
        {
            return $"D:{doc}";
        }

        var r = (ruc ?? string.Empty).Trim();
        if (r.Length > 0)
        {
            return $"R:{r}";
        }

        return inquilinoId is > 0 ? $"I:{inquilinoId}" : "N:" + CuadroMantenimiento.Normalizar(nombre);
    }
}
