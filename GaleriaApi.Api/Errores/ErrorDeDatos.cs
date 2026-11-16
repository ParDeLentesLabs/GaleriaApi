using System.Text.RegularExpressions;

namespace GaleriaApi.Api.Errores;

/// <summary>
/// Errores de SQL Server que en realidad son datos fuera de medida (un texto más largo que su columna, un número que no
/// entra, una fecha fuera de rango) o un registro repetido: se responden 400 o 409 con un mensaje claro en vez de un 500
/// sin explicación (B-04 del CODIGO 123: 103 de las 2 031 pruebas de la batería). Los demás siguen siendo 500.
/// <para>El mensaje nombra la columna, nunca la base ni la tabla.</para>
/// </summary>
public static partial class ErrorDeDatos
{
    private const string TextoLargo = "Un texto es más largo de lo permitido: acórtelo y vuelva a intentarlo.";

    /// <summary>El estado HTTP y el mensaje para el usuario, o null si el error no es de datos.</summary>
    public static (int Estado, string Mensaje)? Traducir(int numero, string? mensaje) => numero switch
    {
        // String or binary data would be truncated (2628 trae la columna; 8152 es el aviso viejo, sin ella).
        2628 => (StatusCodes.Status400BadRequest, Columna(mensaje) is { } columna
            ? $"El campo «{columna}» es más largo de lo permitido: acórtelo y vuelva a intentarlo."
            : TextoLargo),
        8152 => (StatusCodes.Status400BadRequest, TextoLargo),
        // Arithmetic overflow (al convertir a decimal, int o smallint).
        8115 or 220 or 232 => (StatusCodes.Status400BadRequest, "Un importe o número es más grande de lo permitido."),
        // Una fecha que se sale del rango de SQL Server (al sumarle meses o al convertirla).
        517 or 242 => (StatusCodes.Status400BadRequest, "Una fecha está fuera del rango permitido."),
        // Clave o índice único repetido.
        2627 or 2601 => (StatusCodes.Status409Conflict, "Ya existe un registro con esos datos."),
        _ => null,
    };

    /// <summary>
    /// Una <see cref="ArgumentException"/> justa (no sus subclases) lanzada por el código del sistema: es el motivo de una
    /// validación, escrito para el usuario. Las de .NET o de las librerías traen textos técnicos en inglés (F-15).
    /// </summary>
    public static bool EsValidacionDelSistema(Exception ex)
        => ex.GetType() == typeof(ArgumentException)
           && ex.TargetSite?.DeclaringType?.Assembly.GetName().Name?.StartsWith("GaleriaApi", StringComparison.Ordinal) == true;

    private static string? Columna(string? mensaje)
        => mensaje is not null && ColumnaRegex().Match(mensaje) is { Success: true } m ? m.Groups[1].Value : null;

    [GeneratedRegex(@"column '([^']+)'")]
    private static partial Regex ColumnaRegex();
}
