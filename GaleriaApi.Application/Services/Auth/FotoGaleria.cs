namespace GaleriaApi.Application.Services.Auth;

/// <summary>
/// La foto de una galería (la que se ve en la tarjeta al elegirla). Se sube desde Accesos → Galerías y queda en la carpeta de
/// archivos de la API (<c>galerias/{empresaId}/{guid}.ext</c>); <c>dbo.Empresa.Logo</c> guarda esa ruta. La pantalla no la
/// pide por la ruta: la pide a <c>GET api/auth/galerias/{id}/foto</c> con su sesión (ver <see cref="UrlPublica"/>).
/// </summary>
public static class FotoGaleria
{
    /// <summary>2 MB: la pantalla la achica antes de subirla, así que una foto normal queda muy por debajo.</summary>
    public const int TamanioMaximoBytes = 2 * 1024 * 1024;

    public const string Carpeta = "galerias";

    /// <summary>
    /// Lo que recibe la pantalla en <c>logo</c>: la dirección para pedir la foto subida (con su versión, para que el navegador
    /// no muestre la anterior), una dirección web completa si alguien la cargó así en la base, o null para la foto genérica.
    /// </summary>
    public static string? UrlPublica(int empresaId, string? logo)
    {
        if (string.IsNullOrWhiteSpace(logo)) return null;
        var valor = logo.Trim();
        if (valor.StartsWith("https://", StringComparison.OrdinalIgnoreCase) || valor.StartsWith("http://", StringComparison.OrdinalIgnoreCase))
            return valor;
        if (!EsRutaPropia(empresaId, valor)) return null;
        return $"/api/auth/galerias/{empresaId}/foto?v={Path.GetFileNameWithoutExtension(valor)}";
    }

    /// <summary>La ruta relativa que arma la API para esa galería: <c>galerias/{id}/{32 hex}.{jpg|png|webp}</c>.</summary>
    public static bool EsRutaPropia(int empresaId, string? logo)
    {
        if (string.IsNullOrWhiteSpace(logo)) return false;
        var partes = logo.Split('/');
        if (partes.Length != 3 || partes[0] != Carpeta || partes[1] != empresaId.ToString()) return false;
        var nombre = Path.GetFileNameWithoutExtension(partes[2]);
        var ext = Path.GetExtension(partes[2]).TrimStart('.');
        return nombre.Length == 32 && nombre.All(Uri.IsHexDigit) && ContentTypeDe(ext) is not null;
    }

    public static string NuevaRuta(int empresaId, string ext) => $"{Carpeta}/{empresaId}/{Guid.NewGuid():N}.{ext}";

    /// <summary>JPG, PNG o WEBP por su firma de bytes (no por el nombre ni por lo que diga el navegador); null si no es ninguno.</summary>
    public static (string Ext, string ContentType)? TipoPorContenido(ReadOnlySpan<byte> b)
    {
        var tipo = Services.ContratoDocumentoService.TipoPorContenido(b);
        return tipo is { Ext: "pdf" } ? null : tipo;
    }

    public static string? ContentTypeDe(string ext) => ext.ToLowerInvariant() switch
    {
        "jpg" => "image/jpeg",
        "png" => "image/png",
        "webp" => "image/webp",
        _ => null,
    };
}
