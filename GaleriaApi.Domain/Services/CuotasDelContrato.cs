namespace GaleriaApi.Domain.Services;

/// <summary>Una cuota mensual derivada del plazo del contrato.</summary>
public readonly record struct CuotaDelContrato(
    int Mes,
    int Anno,
    DateTime Desde,
    DateTime Hasta,
    decimal Importe);

/// <summary>
/// El contrato manda: el plazo y el pago mensual deciden que meses se le deben cobrar al
/// inquilino. Vive en Domain (sin base de datos) porque de esta regla dependen la deuda que
/// aparece al renovar, lo que se acepta al generar cuotas a mano y el total impreso en el recibo.
/// </summary>
public static class CuotasDelContrato
{
    /// <summary>
    /// Una cuota por cada mes del plazo, contando desde el inicio del contrato. Es el mismo
    /// criterio de la pantalla de Deuda de Alquiler: cada cuota vence el dia equivalente del mes.
    /// </summary>
    public static IReadOnlyList<CuotaDelContrato> Construir(DateTime inicio, int numeroMeses, decimal pagoMensual)
    {
        var cuotas = new List<CuotaDelContrato>();
        if (numeroMeses <= 0 || pagoMensual <= 0)
        {
            return cuotas;
        }

        for (var i = 0; i < numeroMeses; i++)
        {
            var desde = inicio.AddMonths(i);
            cuotas.Add(new CuotaDelContrato(
                Mes:     desde.Month,
                Anno:    desde.Year,
                Desde:   desde,
                Hasta:   inicio.AddMonths(i + 1),
                Importe: pagoMensual));
        }

        return cuotas;
    }

    /// <summary>Total que el contrato compromete: es lo que debe imprimirse en el recibo.</summary>
    public static decimal Total(int numeroMeses, decimal pagoMensual) =>
        numeroMeses <= 0 || pagoMensual <= 0 ? 0m : numeroMeses * pagoMensual;

    /// <summary>
    /// El mes indicado se solapa con el periodo del contrato. Se compara por mes completo
    /// porque un contrato que arranca el 04/09 cubre septiembre, aunque no desde el dia 1.
    /// </summary>
    public static bool CubreElMes(DateTime inicio, DateTime fin, int mes, int anno)
    {
        if (mes < 1 || mes > 12 || anno < 1)
        {
            return false;
        }

        var primerDia = new DateTime(anno, mes, 1);
        var ultimoDia = primerDia.AddMonths(1).AddDays(-1);
        return ultimoDia >= inicio.Date && primerDia <= fin.Date;
    }
}
