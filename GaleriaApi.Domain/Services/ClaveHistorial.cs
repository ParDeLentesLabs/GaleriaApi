namespace GaleriaApi.Domain.Services;

public enum TipoClavePersona
{
    Inquilino,
    Dni,
    Ruc,
    Nombre,
}

/// <summary>A quién se refiere una clave del historial.</summary>
public sealed record ClavePersona(TipoClavePersona Tipo, string Valor)
{
    /// <summary>La marca con la que se reconoce a la persona entre sus filas (ficha, contratos): «D:45678901», «I:7031»…</summary>
    public string Token => $"{Prefijo}:{Valor}";

    private char Prefijo => Tipo switch
    {
        TipoClavePersona.Inquilino => 'I',
        TipoClavePersona.Dni => 'D',
        TipoClavePersona.Ruc => 'R',
        _ => 'N',
    };
}

/// <summary>
/// La clave con la que el historial reconoce a una persona: «I:7031» (su ficha), «D:45678901», «R:20601998877» o
/// «N:NOMBRE», la misma de las cartas de los memorándums (<see cref="MemorandumCartas.ClaveInquilino"/>), para que sirva
/// de enlace en la pantalla.
/// </summary>
public static class ClaveHistorial
{
    private const int LargoMaximo = 200;

    public static ClavePersona? Parsear(string? clave)
    {
        var texto = (clave ?? string.Empty).Trim();
        if (texto.Length < 3 || texto[1] != ':') return null;

        var valor = texto[2..].Trim();
        if (valor.Length == 0 || valor.Length > LargoMaximo) return null;

        return char.ToUpperInvariant(texto[0]) switch
        {
            'I' when int.TryParse(valor, out var id) && id > 0 => new ClavePersona(TipoClavePersona.Inquilino, id.ToString()),
            'D' => new ClavePersona(TipoClavePersona.Dni, valor.ToUpperInvariant()),
            'R' => new ClavePersona(TipoClavePersona.Ruc, valor.ToUpperInvariant()),
            'N' => NombreNormalizado(valor),
            _ => null,
        };
    }

    private static ClavePersona? NombreNormalizado(string valor)
    {
        var normalizado = CuadroMantenimiento.Normalizar(valor);
        return normalizado.Length == 0 ? null : new ClavePersona(TipoClavePersona.Nombre, normalizado);
    }

    /// <summary>
    /// El documento tal como sirve para reconocer a alguien: sin espacios y en mayúsculas. Un valor de relleno («0», «-»,
    /// «00000000», «SN») no identifica a nadie y se descarta: si no, juntaría a todos los que lo comparten.
    /// </summary>
    public static string? DocumentoUtil(string? valor)
    {
        var documento = (valor ?? string.Empty).Trim().ToUpperInvariant();
        if (documento.Length < 5) return null;
        if (!documento.Any(char.IsLetterOrDigit)) return null;
        if (documento.Distinct().Count() == 1) return null;
        return documento;
    }
}
