using System.Globalization;
using System.Text;

namespace GaleriaApi.Domain.Services;

/// <summary>
/// Reglas del cálculo de arbitrios.
///
/// El arbitrio es lo que la administración le paga a la municipalidad por cada tienda. No se le
/// cobra al inquilino, y por eso se calcula y se registra para TODAS las tiendas, tengan o no
/// contrato. El de cada tienda es su metraje por el factor vigente (soles por m²), a céntimos o a
/// soles enteros según se elija al guardar, salvo que se escriba otro importe a mano.
///
/// Cada guardado registra el arbitrio de todas las tiendas del período y reemplaza al guardado
/// anterior del mismo período, que queda en el historial.
/// </summary>
public static class Arbitrios
{
    public const decimal FactorMaximo = 10_000m;
    public const decimal MontoMaximo = 1_000_000m;

    public static class Resultados
    {
        /// <summary>Su arbitrio quedó registrado en el guardado.</summary>
        public const string Generada = "GENERADA";

        /// <summary>Desmarcada: en el período no se registra arbitrio por esa tienda.</summary>
        public const string Excluida = "EXCLUIDA";

        /// <summary>Importe cero: sin metraje, o puesto en cero a mano.</summary>
        public const string SinMonto = "SIN_MONTO";

        /// <summary>
        /// De cuando el arbitrio se cargaba como deuda al inquilino (setiembre de 2026): la tienda
        /// ya tenía su cargo. Solo aparece en guardados de esa época.
        /// </summary>
        public const string YaGenerada = "YA_GENERADA";

        /// <summary>De esa misma época: tienda sin contrato a la que no se le cargó nada.</summary>
        public const string SinContrato = "SIN_CONTRATO";
    }

    private static readonly string[] Meses =
        ["Enero", "Febrero", "Marzo", "Abril", "Mayo", "Junio",
         "Julio", "Agosto", "Setiembre", "Octubre", "Noviembre", "Diciembre"];

    /// <summary>«Setiembre 2026». Es también el texto que se pide escribir para guardar.</summary>
    public static string NombrePeriodo(int mes, int anno) =>
        mes is >= 1 and <= 12 ? $"{Meses[mes - 1]} {anno}" : $"{mes}/{anno}";

    /// <summary>
    /// Guardar reemplaza los arbitrios de todo un período, así que se pide escribir el período.
    /// Da igual mayúsculas, tildes y espacios de más; se acepta también «Septiembre», que es como
    /// lo escribe mucha gente.
    /// </summary>
    public static bool ConfirmacionValida(string? texto, int mes, int anno)
    {
        if (string.IsNullOrWhiteSpace(texto) || mes is < 1 or > 12) return false;
        var escrito = Normalizar(texto);
        var esperado = Normalizar(NombrePeriodo(mes, anno));
        return escrito == esperado
            || (mes == 9 && escrito == Normalizar($"Septiembre {anno}"));
    }

    private static string Normalizar(string texto)
    {
        var sinTildes = new StringBuilder();
        foreach (var c in texto.Normalize(NormalizationForm.FormD))
            if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark)
                sinTildes.Append(c);
        var partes = sinTildes.ToString().ToUpperInvariant()
            .Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        return string.Join(' ', partes);
    }

    /// <summary>
    /// Metraje × factor, a céntimos o, con <paramref name="redondear"/>, a soles enteros hacia
    /// arriba como el sistema anterior. Sin metraje o sin factor no hay arbitrio.
    /// </summary>
    public static decimal CalcularMonto(decimal metraje, decimal factor, bool redondear = false) =>
        metraje <= 0 || factor <= 0
            ? 0m
            : Redondear(metraje * factor, redondear);

    /// <summary>
    /// A céntimos (mitad hacia arriba) o, si se eligió «Redondear», al sol entero siguiente. Es lo
    /// que hace arbitrio.scx desde 2018: guarda metraje × costo por metro (a céntimos) y luego
    /// <c>ceiling(arbitrio)</c>; 69.30 da 70. La web replicaba la copia de 2015, que usaba
    /// ROUND y daba 69.
    /// </summary>
    public static decimal Redondear(decimal monto, bool aSolesEnteros)
    {
        var centimos = Math.Round(monto, 2, MidpointRounding.AwayFromZero);
        return aSolesEnteros ? Math.Ceiling(centimos) : centimos;
    }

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
            throw new ArgumentException("El factor debe ser mayor a cero: es lo que se paga por cada m².");
        if (factor > FactorMaximo)
            throw new ArgumentException($"El factor no puede superar S/ {FactorMaximo:0} por m².");
        if (decimal.Round(factor, 4) != factor)
            throw new ArgumentException("El factor admite como máximo 4 decimales.");
    }

    /// <summary>Importe escrito a mano para una tienda. Cero es válido: la tienda queda sin arbitrio.</summary>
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
    /// Decide qué se registra de cada tienda. El importe final es el calculado con el factor,
    /// salvo que se haya escrito otro a mano; la tienda desmarcada conserva su importe en el
    /// historial, pero no se registra.
    /// </summary>
    public static IReadOnlyList<ArbitrioPlanLinea> Planificar(
        IEnumerable<ArbitrioPlanEntrada> tiendas,
        decimal factor,
        IReadOnlyDictionary<int, decimal>? ajustes,
        IReadOnlySet<int>? excluidas = null,
        bool redondear = false)
    {
        var lineas = new List<ArbitrioPlanLinea>();
        foreach (var tienda in tiendas)
        {
            var calculado = CalcularMonto(tienda.Metraje, factor, redondear);
            // Con «Redondear» todo lo que se guarda va en soles enteros, también lo escrito a mano.
            var final = ajustes is not null && ajustes.TryGetValue(tienda.TiendaId, out var ajuste)
                ? Redondear(ajuste, redondear)
                : calculado;

            var resultado = excluidas is not null && excluidas.Contains(tienda.TiendaId) ? Resultados.Excluida
                          : final <= 0                                                  ? Resultados.SinMonto
                          : Resultados.Generada;

            lineas.Add(new ArbitrioPlanLinea(tienda.TiendaId, calculado, final, resultado));
        }
        return lineas;
    }

    /// <summary>
    /// Si el plan cambia algo respecto del último guardado del período: una tienda que entra o
    /// sale, que se marca o se desmarca, o cuyo importe es otro. El importe de una tienda que
    /// sigue desmarcada no cuenta. Guardar lo mismo otra vez solo ensuciaría el historial.
    /// </summary>
    public static bool CambiaRespectoDe(
        IReadOnlyList<ArbitrioPlanLinea> plan, IReadOnlyDictionary<int, ArbitrioGuardado> guardado)
    {
        if (plan.Count != guardado.Count) return true;

        foreach (var linea in plan)
        {
            if (!guardado.TryGetValue(linea.TiendaId, out var antes)) return true;

            var desmarcadaAhora = linea.Resultado == Resultados.Excluida;
            var desmarcadaAntes = antes.Resultado == Resultados.Excluida;
            if (desmarcadaAhora != desmarcadaAntes) return true;
            if (!desmarcadaAhora && linea.MontoFinal != antes.MontoFinal) return true;
        }
        return false;
    }
}

public sealed record ArbitrioPlanEntrada(int TiendaId, decimal Metraje);

public sealed record ArbitrioPlanLinea(int TiendaId, decimal MontoCalculado, decimal MontoFinal, string Resultado);

/// <summary>Cómo quedó una tienda en un guardado.</summary>
public sealed record ArbitrioGuardado(string Resultado, decimal MontoFinal);
