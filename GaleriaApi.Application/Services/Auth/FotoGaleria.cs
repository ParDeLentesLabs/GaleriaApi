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

    /// <summary>El lado más largo que se acepta (una foto de cámara pasa de sobra; más que esto no es una foto normal).</summary>
    public const int LadoMaximo = 10_000;

    /// <summary>
    /// Ancho y alto leídos de la cabecera de la imagen, o null si la imagen está incompleta o no es lo que dice su firma (B-64:
    /// con solo la firma se aceptaba un PNG truncado y la tarjeta quedaba con la imagen rota). No decodifica la imagen: mira la
    /// estructura (PNG: IHDR al principio e IEND al final; JPG: un SOF antes del primer SOS y el fin FFD9; WEBP: el tamaño de
    /// RIFF y su bloque VP8, VP8L o VP8X) y que las medidas estén entre 1 y <see cref="LadoMaximo"/>.
    /// </summary>
    public static (int Ancho, int Alto)? Medidas(ReadOnlySpan<byte> b, string ext)
    {
        var medidas = ext switch
        {
            "png" => MedidasPng(b),
            "jpg" => MedidasJpg(b),
            "webp" => MedidasWebp(b),
            _ => null,
        };
        return medidas is { Ancho: >= 1 and <= LadoMaximo, Alto: >= 1 and <= LadoMaximo } ? medidas : null;
    }

    private static int Be16(ReadOnlySpan<byte> b, int i) => (b[i] << 8) | b[i + 1];
    private static int Be32(ReadOnlySpan<byte> b, int i) => (int)Math.Min(int.MaxValue, ((uint)b[i] << 24) | ((uint)b[i + 1] << 16) | ((uint)b[i + 2] << 8) | b[i + 3]);
    private static int Le16(ReadOnlySpan<byte> b, int i) => b[i] | (b[i + 1] << 8);
    private static int Le24(ReadOnlySpan<byte> b, int i) => b[i] | (b[i + 1] << 8) | (b[i + 2] << 16);
    private static long Le32(ReadOnlySpan<byte> b, int i) => b[i] | ((long)b[i + 1] << 8) | ((long)b[i + 2] << 16) | ((long)b[i + 3] << 24);
    private static bool Es(ReadOnlySpan<byte> b, int i, string ascii)
    {
        if (i < 0 || i + ascii.Length > b.Length) return false;
        for (var k = 0; k < ascii.Length; k++) if (b[i + k] != ascii[k]) return false;
        return true;
    }

    private static (int Ancho, int Alto)? MedidasPng(ReadOnlySpan<byte> b)
    {
        // firma (8) + largo (4) + «IHDR» (4) + ancho y alto (8) … y el archivo termina con el bloque IEND (12 bytes).
        if (b.Length < 8 + 25 + 12 || !Es(b, 12, "IHDR") || !Es(b, b.Length - 8, "IEND")) return null;
        return (Be32(b, 16), Be32(b, 20));
    }

    private static (int Ancho, int Alto)? MedidasJpg(ReadOnlySpan<byte> b)
    {
        var i = 2; // después de FFD8
        while (i + 4 <= b.Length)
        {
            if (b[i] != 0xFF) return null;
            var m = b[i + 1];
            if (m == 0xFF) { i++; continue; }                                   // relleno
            if (m == 0x01 || m is >= 0xD0 and <= 0xD7) { i += 2; continue; }     // marcas sin largo
            if (m is 0xD9 or 0xDA) return null;                                  // fin o datos antes de las medidas
            var largo = Be16(b, i + 2);
            if (largo < 2 || i + 2 + largo > b.Length) return null;
            if (m is >= 0xC0 and <= 0xCF and not 0xC4 and not 0xC8 and not 0xCC)
            {
                if (largo < 7) return null;
                // la imagen tiene que terminar (FFD9) después de esta cabecera
                ReadOnlySpan<byte> eoi = [0xFF, 0xD9];
                var fin = b[(i + 2 + largo)..].LastIndexOf(eoi);
                return fin < 0 ? null : (Be16(b, i + 7), Be16(b, i + 5));
            }
            i += 2 + largo;
        }
        return null;
    }

    private static (int Ancho, int Alto)? MedidasWebp(ReadOnlySpan<byte> b)
    {
        if (b.Length < 30 || Le32(b, 4) + 8 > b.Length) return null; // RIFF dice más de lo que llegó: incompleta
        if (Es(b, 12, "VP8 ") && b[23] == 0x9D && b[24] == 0x01 && b[25] == 0x2A)
            return (Le16(b, 26) & 0x3FFF, Le16(b, 28) & 0x3FFF);
        if (Es(b, 12, "VP8L") && b[20] == 0x2F)
            return (1 + (b[21] | ((b[22] & 0x3F) << 8)), 1 + ((b[22] >> 6) | (b[23] << 2) | ((b[24] & 0x0F) << 10)));
        if (Es(b, 12, "VP8X"))
            return (1 + Le24(b, 24), 1 + Le24(b, 27));
        return null;
    }

    public static string? ContentTypeDe(string ext) => ext.ToLowerInvariant() switch
    {
        "jpg" => "image/jpeg",
        "png" => "image/png",
        "webp" => "image/webp",
        _ => null,
    };
}
