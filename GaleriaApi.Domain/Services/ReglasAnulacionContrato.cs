using System.Globalization;
using GaleriaApi.Domain.Entities;

namespace GaleriaApi.Domain.Services;

/// <summary>
/// Cuándo se puede anular un contrato y qué pasa al hacerlo (N-01). Un contrato que ya cobró algo no se anula: es historia
/// de la tienda y del inquilino (si terminó, queda VENCIDO; si se firmó mal, primero se anulan sus recibos). Uno sin cobros
/// —firmado por error o a futuro— se anula: se quitan sus cuotas pendientes en el mismo acto, para que no queden deudas de un
/// contrato que ya no existe. Todo queda registrado: quién, cuándo y por qué.
/// </summary>
public static class ReglasAnulacionContrato
{
    public const int MotivoMinimo = 10;
    public const int MotivoMaximo = 400;

    public static EvaluacionAnulacion Evaluar(ResumenAnulacionContrato r)
    {
        var impedimentos = new List<string>();

        if (r.YaAnulado)
        {
            impedimentos.Add("El contrato ya está anulado.");
        }

        if (r.RecibosVigentes > 0)
        {
            impedimentos.Add(
                $"Tiene {Plural(r.RecibosVigentes, "recibo de cobro vigente", "recibos de cobro vigentes")} ({Importes(r.RecibosSoles, r.RecibosDolares)}). " +
                "Un contrato con cobros no se anula. Si se firmó por error, la administración anula primero esos recibos en «Anulación de Recibos»; " +
                "si el contrato terminó, se deja VENCIDO.");
        }

        if (r.CuotasCobradas > 0 && r.RecibosVigentes == 0)
        {
            impedimentos.Add(
                $"Tiene {Plural(r.CuotasCobradas, "cuota cobrada", "cuotas cobradas")}. Un contrato con cobros no se anula: anule esos cobros primero.");
        }

        if (r.CuotasConPagoACuenta > 0)
        {
            impedimentos.Add(
                $"Tiene {Plural(r.CuotasConPagoACuenta, "cuota con un pago a cuenta", "cuotas con pagos a cuenta")}. Anule esos cobros primero.");
        }

        if (r.CuotasConDescuento > 0)
        {
            impedimentos.Add(
                $"Tiene {Plural(r.CuotasConDescuento, "cuota con un descuento aplicado", "cuotas con descuentos aplicados")}. Quite esos descuentos en «Descuentos» primero.");
        }

        var puede = impedimentos.Count == 0;
        return new EvaluacionAnulacion
        {
            PuedeAnular = puede,
            Impedimentos = impedimentos,
            Efectos = puede ? ArmarEfectos(r) : [],
        };
    }

    private static List<string> ArmarEfectos(ResumenAnulacionContrato r)
    {
        var efectos = new List<string>();

        var soles = r.Cuotas.Where(c => !EsDolares(c.Moneda)).Sum(c => c.Importe);
        var dolares = r.Cuotas.Where(c => EsDolares(c.Moneda)).Sum(c => c.Importe);
        if (r.Cuotas.Count > 0 || r.CargosCuentaCorriente.Count > 0)
        {
            var partes = new List<string>();
            if (r.Cuotas.Count > 0)
            {
                partes.Add($"{Plural(r.Cuotas.Count, "cuota pendiente", "cuotas pendientes")} por {Importes(soles, dolares)}");
            }

            if (r.CargosCuentaCorriente.Count > 0)
            {
                partes.Add($"{Plural(r.CargosCuentaCorriente.Count, "cargo sin cobrar de la cuenta corriente", "cargos sin cobrar de la cuenta corriente")}");
            }

            efectos.Add($"Se quitan {string.Join(" y ", partes)}: no queda deuda de este contrato.");
        }
        else
        {
            efectos.Add("No tiene cuotas ni cargos pendientes: no hay deuda que quitar.");
        }

        efectos.Add(EfectoEnLaTienda(r));

        if (r.RegRenovadoDe is { } anterior)
        {
            efectos.Add(
                $"Este contrato era la renovación del Reg {anterior}, que sigue VENCIDO. Para renovarlo de nuevo se registra otro contrato.");
        }

        if (r.RegRenovadoPor is { } siguiente)
        {
            efectos.Add($"El contrato siguiente (Reg {siguiente}) no se toca.");
        }

        if (r.Adendas > 0)
        {
            efectos.Add($"{Plural(r.Adendas, "adenda queda", "adendas quedan")} en el historial del contrato anulado.");
        }

        efectos.Add("El contrato sigue apareciendo en el historial del inquilino y de la tienda, marcado como ANULADO, con quién lo anuló, cuándo y por qué. Ya no se cobra, no sale en las listas y no se puede reabrir.");
        return efectos;
    }

    private static string EfectoEnLaTienda(ResumenAnulacionContrato r)
    {
        var tienda = string.IsNullOrWhiteSpace(r.Tienda) ? "la tienda" : $"la tienda {r.Tienda}";
        var situacion = (r.Situacion ?? string.Empty).Trim().ToUpperInvariant();

        if (situacion == ContratoSiguiente.Futuro)
        {
            return r.RegOtroContrato is { } vigente
                ? $"{Capitalizar(tienda)} sigue con su contrato vigente (Reg {vigente}): este todavía no había empezado."
                : $"{Capitalizar(tienda)} no cambia: este contrato todavía no había empezado.";
        }

        if (situacion != ContratoSiguiente.Actual)
        {
            return $"{Capitalizar(tienda)} no cambia: este contrato ya no estaba vigente.";
        }

        if (r.RegOtroContrato is { } otro)
        {
            var desde = r.InicioOtroContrato is { } inicio ? $" el {inicio.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture)}" : string.Empty;
            return $"{Capitalizar(tienda)} queda sin contrato vigente hasta que empiece el contrato a futuro (Reg {otro}){desde}.";
        }

        return $"{Capitalizar(tienda)} queda LIBRE.";
    }

    private static string Capitalizar(string texto) => texto.Length == 0 ? texto : char.ToUpperInvariant(texto[0]) + texto[1..];

    private static bool EsDolares(string? moneda) => Monedas.EsDolares(moneda);

    private static string Plural(int n, string singular, string plural) => $"{n} {(n == 1 ? singular : plural)}";

    private static string Importes(decimal soles, decimal dolares)
    {
        var partes = new List<string>();
        if (soles != 0m || dolares == 0m) partes.Add($"S/ {soles.ToString("N2", CultureInfo.InvariantCulture)}");
        if (dolares != 0m) partes.Add($"US$ {dolares.ToString("N2", CultureInfo.InvariantCulture)}");
        return string.Join(" y ", partes);
    }
}
