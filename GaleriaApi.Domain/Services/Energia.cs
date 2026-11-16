namespace GaleriaApi.Domain.Services;

/// <summary>
/// Reglas del cálculo de consumo de energía eléctrica, como la pantalla FoxPro «Calculo de Consumo de
/// Energia Electrica» (calculo_luz.scx de 2018).
///
/// Cada tienda tiene su L. Anterior y su L. Actual: la diferencia son los kW consumidos y el consumo
/// en soles es esa diferencia por el factor (soles por kW), redondeado hacia arriba a soles enteros
/// como hacía FoxPro (CEILING) o, sin «Redondear», a céntimos. La deuda del mes se le carga al
/// inquilino en CtaCte con el concepto E004.
///
/// El ciclo de lecturas es el de FoxPro, con dos resguardos para que ningún paso borre lecturas:
/// 1. Se escribe la lectura del medidor en «Lect. Manual».
/// 2. «Convertir Lectura Actual en Lectura Anterior», solo en las tiendas que tienen L. Actual: las
///    que ya están en cero ya se convirtieron, y repetirlo borraría su L. Anterior.
/// 3. «Convertir Lectura Manual en Lectura Actual», solo en las tiendas con lectura manual cuya
///    L. Actual ya se convirtió: si no, la lectura nueva pisaría la del mes sin haberla pasado.
/// </summary>
public static class Energia
{
    /// <summary>Concepto de la deuda: el de FoxPro y el del plan de cuentas.</summary>
    public const string CConcepto = "E004";

    /// <summary>Código con que la web generaba antes esta deuda: cuenta como la misma.</summary>
    public const string CConceptoAnterior = "LUZ";

    public const string Concepto = "ENERGIA ELECTRICA";

    /// <summary>En dbo.Constantes. El factor se llama LUZ, como en consta.dbf del sistema anterior.</summary>
    public const string ClaveFactor = "LUZ";
    public const string ClaveRedondear = "LUZ_REDONDEAR";

    public const decimal FactorPorDefecto = 1m;
    public const decimal FactorMaximo = 1_000m;

    /// <summary>Las lecturas del padrón son decimal(10,2).</summary>
    public const decimal LecturaMaxima = 99_999_999.99m;

    /// <summary>Las tres columnas que se escriben en la grilla.</summary>
    public static class Campos
    {
        public const string Anterior = "anterior";
        public const string Actual = "actual";
        public const string Manual = "manual";

        public static bool EsValido(string? campo) => campo is Anterior or Actual or Manual;

        public static string Nombre(string campo) => campo switch
        {
            Anterior => "L. Anterior",
            Actual => "L. Actual",
            _ => "lectura manual",
        };
    }

    /// <summary>Qué pasa con cada tienda al generar la deuda del mes.</summary>
    public static class Resultados
    {
        public const string Generar = "GENERAR";
        public const string YaGenerada = "YA_GENERADA";
        public const string Desmarcada = "DESMARCADA";
        public const string Libre = "LIBRE";
        public const string SinConsumo = "SIN_CONSUMO";
    }

    /// <summary>kW consumidos: L. Actual − L. Anterior. Negativa si el medidor se leyó mal o se cambió.</summary>
    public static decimal Diferencia(decimal anterior, decimal actual) => actual - anterior;

    /// <summary>
    /// Consumo en soles: diferencia × factor. Con «Redondear», hacia arriba a soles enteros como FoxPro
    /// (161.20 → 162); si no, a céntimos. Sin diferencia positiva o sin factor no hay consumo.
    /// </summary>
    public static decimal CalcularConsumo(decimal anterior, decimal actual, decimal factor, bool redondear)
    {
        var diferencia = actual - anterior;
        if (diferencia <= 0 || factor <= 0) return 0m;

        var importe = diferencia * factor;
        return redondear ? Math.Ceiling(importe) : Math.Round(importe, 2, MidpointRounding.AwayFromZero);
    }

    public static void ValidarFactor(decimal factor)
    {
        if (factor <= 0)
            throw new ArgumentException("El factor debe ser mayor a cero: es el precio en soles de cada kW.");
        if (factor > FactorMaximo)
            throw new ArgumentException($"El factor no puede pasar de S/ {FactorMaximo:0} por kW.");
        if (decimal.Round(factor, 4) != factor)
            throw new ArgumentException("El factor admite hasta 4 decimales.");
    }

    public static void ValidarLectura(decimal lectura, string campo)
    {
        var nombre = Campos.Nombre(campo);
        if (lectura < 0)
            throw new ArgumentException($"La {nombre} no puede ser negativa.");
        if (lectura > LecturaMaxima)
            throw new ArgumentException($"La {nombre} no puede pasar de {LecturaMaxima:0.00}.");
        if (decimal.Round(lectura, 2) != lectura)
            throw new ArgumentException($"La {nombre} admite hasta 2 decimales.");
    }

    /// <summary>
    /// Qué tiendas generan deuda: marcadas, con consumo, no libres y sin la deuda del mes ya generada.
    /// Es el filtro de FoxPro (CONSUMO&gt;0, marca_l="X", libre vacío, activo≠N, situacion=ACTUAL) más
    /// la deuda ya generada, que FoxPro también saltaba al grabar.
    /// </summary>
    public static IReadOnlyList<EnergiaPlanLinea> PlanificarDeuda(
        IEnumerable<EnergiaPlanEntrada> filas, decimal factor, bool redondear, IReadOnlySet<int>? excluidas)
    {
        var plan = new List<EnergiaPlanLinea>();
        foreach (var f in filas)
        {
            var consumo = CalcularConsumo(f.Anterior, f.Actual, factor, redondear);
            var resultado = f.YaGenerada ? Resultados.YaGenerada
                : excluidas?.Contains(f.PadronId) == true ? Resultados.Desmarcada
                : f.Libre ? Resultados.Libre
                : consumo <= 0 ? Resultados.SinConsumo
                : Resultados.Generar;
            plan.Add(new EnergiaPlanLinea(f.PadronId, consumo, resultado));
        }
        return plan;
    }
}

public sealed record EnergiaPlanEntrada(int PadronId, decimal Anterior, decimal Actual, bool Libre, bool YaGenerada);

public sealed record EnergiaPlanLinea(int PadronId, decimal Consumo, string Resultado);
