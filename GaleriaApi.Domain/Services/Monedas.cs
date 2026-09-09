using System.Globalization;
using System.Text;

namespace GaleriaApi.Domain.Services;

/// <summary>
/// La moneda llega escrita de muchas formas: el padron guarda "Dolares" o "Dólares"
/// segun por donde se creo el contrato, FoxPro dejo "ME" y "MN", y las pantallas
/// mandan "DOLARES" o "US$". Comparar el texto tal cual salia caro: una cuota de un
/// contrato en "Dólares" (con tilde, que es lo que graba la pantalla de contratos)
/// no coincidia con "DOLARES" y el alquiler se registraba en soles.
/// </summary>
public static class Monedas
{
    public const string Soles = "SOLES";
    public const string Dolares = "DOLARES";

    /// <summary>Devuelve siempre SOLES o DOLARES, sin tildes y en mayusculas.</summary>
    public static string Normalizar(string? moneda)
    {
        var v = SinTildes(moneda).Trim().ToUpperInvariant();
        if (v.Length == 0) return Soles;

        // 'D' cubre DOLARES, DOLAR y DOLARES AMERICANOS; el resto son los codigos
        // heredados de FoxPro y los simbolos que se escriben a mano.
        if (v[0] == 'D' || v == "ME" || v == "$" || v == "US$" || v.StartsWith("US"))
            return Dolares;

        return Soles;
    }

    public static bool EsDolares(string? moneda) => Normalizar(moneda) == Dolares;

    private static string SinTildes(string? texto)
    {
        if (string.IsNullOrEmpty(texto)) return string.Empty;

        var descompuesto = texto.Normalize(NormalizationForm.FormD);
        var sb = new StringBuilder(descompuesto.Length);
        foreach (var c in descompuesto)
        {
            if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark)
                sb.Append(c);
        }
        return sb.ToString().Normalize(NormalizationForm.FormC);
    }
}
