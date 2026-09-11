namespace GaleriaApi.Domain.Services;

/// <summary>
/// Reglas del cálculo de arbitrios.
///
/// El arbitrio de una tienda es su metraje por el factor vigente (soles por m²), redondeado
/// a céntimos. Se calcula para TODAS las tiendas del catálogo, tengan o no contrato, porque
/// el arbitrio municipal lo genera el local y no el inquilino. Pero solo se convierte en deuda
/// cobrable donde hay un contrato activo: una tienda libre no tiene a quién cobrarle, así que
/// su parte queda registrada en el histórico de la generación, a cargo de la galería.
/// </summary>
public static class Arbitrios
{
    public const string CodigoConcepto = "ARB";
    public const string Concepto = "ARBITRIOS";

    /// <summary>
    /// Mismo grupo que la luz y el agua: la cuota aparece en el panel de mantenimiento de
    /// Cobranza con su concepto, y Deudores la cuenta una sola vez frente a su cargo en CtaCte
    /// (deduplica por tienda, contrato, grupo y período).
    /// </summary>
    public const string Grupo = "MANTENIMIENTO";

    public const decimal FactorMaximo = 10_000m;
    public const decimal MontoMaximo = 1_000_000m;

    public static class Resultados
    {
        /// <summary>Tenía contrato e importe: se creó la deuda.</summary>
        public const string Generada = "GENERADA";

        /// <summary>Tenía contrato pero ya existía el cargo del período: no se duplica.</summary>
        public const string YaGenerada = "YA_GENERADA";

        /// <summary>Sin contrato activo: se calcula y se guarda, pero no hay a quién cobrarle.</summary>
        public const string SinContrato = "SIN_CONTRATO";

        /// <summary>Con contrato pero importe cero (sin metraje o exonerada a mano).</summary>
        public const string SinMonto = "SIN_MONTO";
    }

    /// <summary>Metraje × factor, redondeado a céntimos. Sin metraje o sin factor no hay arbitrio.</summary>
    public static decimal CalcularMonto(decimal metraje, decimal factor) =>
        metraje <= 0 || factor <= 0
            ? 0m
            : Math.Round(metraje * factor, 2, MidpointRounding.AwayFromZero);

    /// <summary>
    /// El factor que reparte un monto total entre los metros de la galería. Es como se
    /// calculaba en el sistema anterior («Costo x Metro» = monto total ÷ total de metros).
    /// </summary>
    public static decimal FactorDesdeTotal(decimal montoTotal, decimal totalMetros) =>
        montoTotal <= 0 || totalMetros <= 0
            ? 0m
            : Math.Round(montoTotal / totalMetros, 4, MidpointRounding.AwayFromZero);

    public static void ValidarFactor(decimal factor)
    {
        if (factor <= 0)
            throw new ArgumentException("El factor debe ser mayor a cero: es lo que se cobra por cada m².");
        if (factor > FactorMaximo)
            throw new ArgumentException($"El factor no puede superar S/ {FactorMaximo:0} por m².");
        if (decimal.Round(factor, 4) != factor)
            throw new ArgumentException("El factor admite como máximo 4 decimales.");
    }

    /// <summary>Importe escrito a mano para una tienda. Cero es válido: la deja sin cobrar.</summary>
    public static void ValidarAjuste(decimal monto)
    {
        if (monto < 0)
            throw new ArgumentException("El importe de una tienda no puede ser negativo.");
        if (monto > MontoMaximo)
            throw new ArgumentException($"El importe de una tienda no puede superar S/ {MontoMaximo:0}.");
        if (decimal.Round(monto, 2) != monto)
            throw new ArgumentException("El importe admite como máximo 2 decimales.");
    }

    /// <summary>
    /// Decide qué pasa con cada tienda en una generación. El importe final es el calculado
    /// con el factor, salvo que se haya escrito otro a mano. La falta de contrato manda sobre
    /// todo lo demás: sin contrato no hay deuda aunque la tienda tenga cargos antiguos.
    /// </summary>
    public static IReadOnlyList<ArbitrioPlanLinea> Planificar(
        IEnumerable<ArbitrioPlanEntrada> tiendas,
        decimal factor,
        IReadOnlyDictionary<int, decimal>? ajustes)
    {
        var lineas = new List<ArbitrioPlanLinea>();
        foreach (var tienda in tiendas)
        {
            var calculado = CalcularMonto(tienda.Metraje, factor);
            var final = ajustes is not null && ajustes.TryGetValue(tienda.TiendaId, out var ajuste)
                ? ajuste
                : calculado;

            var resultado = !tienda.TieneContrato ? Resultados.SinContrato
                          : tienda.YaGenerada     ? Resultados.YaGenerada
                          : final <= 0            ? Resultados.SinMonto
                          : Resultados.Generada;

            lineas.Add(new ArbitrioPlanLinea(tienda.TiendaId, calculado, final, resultado));
        }
        return lineas;
    }
}

public sealed record ArbitrioPlanEntrada(int TiendaId, decimal Metraje, bool TieneContrato, bool YaGenerada);

public sealed record ArbitrioPlanLinea(int TiendaId, decimal MontoCalculado, decimal MontoFinal, string Resultado);
