namespace GaleriaApi.Domain.Services;

/// <summary>
/// El factor del agua (soles por m³). La pantalla arrancaba siempre en 1.00 y el factor no se guardaba en
/// ningún lado: si nadie lo corregía a mano cada mes, las lecturas nuevas se cobraban a S/ 1.00 aunque el
/// mes anterior se hubiera cobrado a 2.50 (B-51 del CODIGO 123). Ahora cada cambio queda en un histórico.
/// </summary>
public static class ReglasFactorServicio
{
    public const string Agua = "AGUA";

    /// <summary>Cuántos cambios devuelve el histórico de la pantalla.</summary>
    public const int MaximoHistorial = 20;

    /// <summary>Hace falta un registro nuevo en el histórico: no había ninguno o el factor cambió.</summary>
    public static bool HayQueAnotar(decimal? ultimo, decimal nuevo) => ultimo is null || ultimo.Value != nuevo;

    /// <summary>
    /// Sin histórico (las lecturas guardadas antes de que existiera), el factor con que se guardaron se
    /// deduce de ellas: importe ÷ consumo redondeado al céntimo, el que más se repite. Null si no hay
    /// ninguna lectura con consumo e importe.
    /// </summary>
    public static decimal? Deducir(IEnumerable<(decimal Consumo, decimal Importe)> lecturas)
        => lecturas
            .Where(l => l.Consumo > 0 && l.Importe > 0)
            .Select(l => Math.Round(l.Importe / l.Consumo, 2, MidpointRounding.AwayFromZero))
            .GroupBy(f => f)
            .OrderByDescending(g => g.Count())
            .ThenByDescending(g => g.Key)
            .Select(g => (decimal?)g.Key)
            .FirstOrDefault();
}
