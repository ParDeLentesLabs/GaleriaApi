using System.Globalization;
using System.Text;

namespace GaleriaApi.Domain.Services;

/// <summary>Cargo de mantenimiento de la cuenta corriente (CTA_CTE), con el código del concepto.</summary>
public sealed record CargoMantenimiento(
    int Id,
    string? Codigo,
    string? Concepto,
    int Mes,
    int Anno,
    decimal Importe,
    DateTime? Vence,
    DateTime? Hasta);

/// <summary>Cuota de mantenimiento de la web (Movimiento) con sus pagos y su descuento.</summary>
/// <param name="ImporteNeto">Importe que se cobra: un descuento ya lo rebajó.</param>
public sealed record CuotaMantenimiento(
    int Id,
    string? Concepto,
    int Mes,
    int Anno,
    decimal ImporteNeto,
    decimal Descuento,
    decimal Pagado,
    bool Cancelada,
    DateTime? Vence);

/// <summary>Un cargo del contrato con lo que se cobró, lo que se descontó y lo que falta.</summary>
/// <param name="Clave">Columna del cuadro: el código del concepto (sus equivalentes juntos) o su nombre.</param>
public sealed record CargoConciliado(
    string Clave,
    string? Codigo,
    string Nombre,
    int Mes,
    int Anno,
    decimal Importe,
    decimal Descuento,
    decimal Pagado,
    decimal Saldo,
    DateTime? Vence,
    DateTime? Hasta)
{
    public int Periodo => Anno * 100 + Mes;
}

/// <summary>Una fila del cuadro de Recibos de Mantenimiento para un mes.</summary>
public sealed record FilaCuadroMantenimiento
{
    /// <summary>Cargos del mes por columna (<see cref="CargoConciliado.Clave"/>).</summary>
    public IReadOnlyDictionary<string, decimal> Montos { get; init; } = new Dictionary<string, decimal>();
    public decimal TotalMes { get; init; }
    /// <summary>Cargos de los meses anteriores, cobrados o no (FoxPro «danterior»).</summary>
    public decimal CargosAnteriores { get; init; }
    /// <summary>Todo lo cargado hasta el mes (FoxPro «ttotal»).</summary>
    public decimal TotalDeuda { get; init; }
    public decimal Cobrado { get; init; }
    public decimal Descuento { get; init; }
    /// <summary>Lo que quedó sin pagar de los meses anteriores (FoxPro «S.A. real»).</summary>
    public decimal SaldoAnterior { get; init; }
    /// <summary>Lo que falta del mes.</summary>
    public decimal SaldoMes { get; init; }
    /// <summary>Lo que se debe hasta el mes: saldo anterior + saldo del mes (FoxPro «por cobrar»).</summary>
    public decimal PorCobrar { get; init; }
    public DateTime? UltimoDiaPago { get; init; }
    public DateTime? LecturaHasta { get; init; }
    public bool TieneCargoMes { get; init; }
}

/// <summary>
/// Cuadro de Recibos de Mantenimiento de FoxPro (cuadro_x): por contrato y para un mes, los cargos
/// del mes por concepto, lo cargado antes, lo cobrado y lo que falta.
/// <para>La web registra cada cargo dos veces: la línea de CtaCte (con el código del concepto, como
/// FoxPro) y la cuota de Movimiento, que es la que recibe los pagos y los descuentos. Aquí se juntan:
/// cada cuota se empareja con su línea de CtaCte del mismo mes y concepto. Las líneas de CtaCte sin
/// cuota son cargos heredados; se van cubriendo, del más antiguo al más nuevo, con lo cobrado que no
/// quedó aplicado a ninguna cuota.</para>
/// </summary>
public static class CuadroMantenimiento
{
    private const decimal Tolerancia = DistribucionPagoCuotas.Tolerancia;

    /// <param name="codigoPorNombre">Código del concepto a partir de su nombre, para las cuotas sin línea de CtaCte.</param>
    public static IReadOnlyList<CargoConciliado> Conciliar(
        IReadOnlyList<CargoMantenimiento> cargos,
        IReadOnlyList<CuotaMantenimiento> cuotas,
        decimal pagosSinAplicar,
        Func<string?, string?>? codigoPorNombre = null)
    {
        var libres = cargos.OrderBy(c => c.Anno).ThenBy(c => c.Mes).ThenBy(c => c.Id).ToList();
        var resultado = new List<CargoConciliado>();

        foreach (var cuota in cuotas.OrderBy(c => c.Anno).ThenBy(c => c.Mes).ThenBy(c => c.Id))
        {
            var nombreCuota = Normalizar(cuota.Concepto);
            var codigoCuota = codigoPorNombre?.Invoke(cuota.Concepto);
            var par = libres.FirstOrDefault(c => c.Mes == cuota.Mes && c.Anno == cuota.Anno && Normalizar(c.Concepto) == nombreCuota)
                ?? (codigoCuota is null
                    ? null
                    : libres.FirstOrDefault(c => c.Mes == cuota.Mes && c.Anno == cuota.Anno
                        && ConceptosEquivalentes.Canonico(c.Codigo) == ConceptosEquivalentes.Canonico(codigoCuota)));
            if (par is not null)
            {
                libres.Remove(par);
            }

            var neto = Math.Max(0m, cuota.ImporteNeto);
            var descuento = Math.Max(0m, cuota.Descuento);
            var pagado = cuota.Cancelada ? neto : Math.Clamp(cuota.Pagado, 0m, neto);
            var codigo = par?.Codigo ?? codigoCuota;
            var nombre = Texto(par?.Concepto) ?? Texto(cuota.Concepto) ?? codigo ?? "MANTENIMIENTO";

            resultado.Add(new CargoConciliado(
                Clave: ClaveDe(codigo, nombre),
                Codigo: Texto(codigo),
                Nombre: nombre,
                Mes: cuota.Mes,
                Anno: cuota.Anno,
                Importe: neto + descuento,
                Descuento: descuento,
                Pagado: pagado,
                Saldo: neto - pagado,
                Vence: par?.Vence ?? cuota.Vence,
                Hasta: par?.Hasta));
        }

        // Cargos heredados, sin cuota: los cubre lo cobrado que no se aplicó a ninguna cuota.
        var disponible = Math.Max(0m, pagosSinAplicar);
        foreach (var cargo in libres)
        {
            var importe = Math.Max(0m, cargo.Importe);
            var pagado = Math.Min(importe, disponible);
            disponible -= pagado;
            var nombre = Texto(cargo.Concepto) ?? Texto(cargo.Codigo) ?? "MANTENIMIENTO";

            resultado.Add(new CargoConciliado(
                Clave: ClaveDe(cargo.Codigo, nombre),
                Codigo: Texto(cargo.Codigo),
                Nombre: nombre,
                Mes: cargo.Mes,
                Anno: cargo.Anno,
                Importe: importe,
                Descuento: 0m,
                Pagado: pagado,
                Saldo: importe - pagado,
                Vence: cargo.Vence,
                Hasta: cargo.Hasta));
        }

        return resultado;
    }

    /// <summary>La fila del cuadro para el mes: solo cuenta lo cargado hasta ese mes.</summary>
    public static FilaCuadroMantenimiento Fila(IReadOnlyList<CargoConciliado> cargos, int mes, int anno)
    {
        var periodo = anno * 100 + mes;
        var hasta = cargos.Where(c => c.Periodo <= periodo).ToList();
        var delMes = hasta.Where(c => c.Periodo == periodo).ToList();
        var anteriores = hasta.Where(c => c.Periodo < periodo).ToList();

        var montos = delMes
            .GroupBy(c => c.Clave)
            .ToDictionary(g => g.Key, g => Math.Round(g.Sum(c => c.Importe), 2));

        var totalMes = Math.Round(delMes.Sum(c => c.Importe), 2);
        var cargosAnteriores = Math.Round(anteriores.Sum(c => c.Importe), 2);

        return new FilaCuadroMantenimiento
        {
            Montos = montos,
            TotalMes = totalMes,
            CargosAnteriores = cargosAnteriores,
            TotalDeuda = totalMes + cargosAnteriores,
            Cobrado = Math.Round(hasta.Sum(c => c.Pagado), 2),
            Descuento = Math.Round(hasta.Sum(c => c.Descuento), 2),
            SaldoAnterior = Math.Round(anteriores.Sum(c => c.Saldo), 2),
            SaldoMes = Math.Round(delMes.Sum(c => c.Saldo), 2),
            PorCobrar = Math.Round(hasta.Sum(c => c.Saldo), 2),
            UltimoDiaPago = MaxFecha(delMes.Select(c => c.Vence)),
            LecturaHasta = MaxFecha(delMes.Select(c => c.Hasta)),
            TieneCargoMes = totalMes > Tolerancia,
        };
    }

    private static DateTime? MaxFecha(IEnumerable<DateTime?> fechas)
    {
        DateTime? max = null;
        foreach (var f in fechas)
        {
            if (f is not null && (max is null || f.Value.Date > max.Value))
            {
                max = f.Value.Date;
            }
        }
        return max;
    }

    /// <summary>Columna del cuadro: el código (con sus equivalentes juntos) o, si no hay código, el nombre.</summary>
    public static string ClaveDe(string? codigo, string? nombre)
    {
        var cod = Texto(codigo);
        return cod is not null ? ConceptosEquivalentes.Canonico(cod) : "N:" + Normalizar(nombre);
    }

    /// <summary>Mayúsculas, sin tildes ni espacios de más: así se comparan los nombres de concepto.</summary>
    public static string Normalizar(string? texto)
    {
        if (string.IsNullOrWhiteSpace(texto))
        {
            return string.Empty;
        }

        var descompuesto = texto.Trim().ToUpperInvariant().Normalize(NormalizationForm.FormD);
        var sb = new StringBuilder(descompuesto.Length);
        var espacio = false;
        foreach (var c in descompuesto)
        {
            if (CharUnicodeInfo.GetUnicodeCategory(c) == UnicodeCategory.NonSpacingMark)
            {
                continue;
            }

            if (char.IsWhiteSpace(c))
            {
                if (!espacio) sb.Append(' ');
                espacio = true;
                continue;
            }

            sb.Append(c);
            espacio = false;
        }
        return sb.ToString().Normalize(NormalizationForm.FormC);
    }

    private static string? Texto(string? valor) => string.IsNullOrWhiteSpace(valor) ? null : valor.Trim();
}
