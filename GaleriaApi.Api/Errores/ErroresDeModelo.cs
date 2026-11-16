using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;

namespace GaleriaApi.Api.Errores;

/// <summary>
/// Respuesta en español para los datos que no pasan la validación del modelo (un valor que no se puede leer o un texto más
/// largo que su campo): antes salía el texto técnico en inglés de ASP.NET, con nombres internos como System.Decimal, y sin
/// «message», que es lo que muestran las pantallas (I-02 del CODIGO 123: 345 de las respuestas 400 de la batería).
/// </summary>
public static partial class ErroresDeModelo
{
    /// <summary>ASP.NET dice que falta el cuerpo entero cuando no puede leer uno de sus campos.</summary>
    public const string SinCuerpo = "faltan los datos del pedido o no tienen el formato esperado";

    public static IActionResult Respuesta(ActionContext contexto)
    {
        // Los parámetros que vienen en el cuerpo: si falta uno de ellos faltan «los datos del pedido»; si falta uno de la
        // dirección (?tienda=…) se nombra el dato (I-08 del CODIGO 123).
        var cuerpo = contexto.ActionDescriptor.Parameters
            .Where(p => p.BindingInfo?.BindingSource == BindingSource.Body)
            .Select(p => p.Name)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        var detalles = Mensajes(contexto.ModelState, cuerpo);
        var message = detalles.Count == 0
            ? "Los datos enviados no son válidos."
            : "Hay datos que no son válidos: " + string.Join("; ", detalles.Take(3)) + (detalles.Count > 3 ? "…" : ".");
        return new BadRequestObjectResult(new { message, errores = detalles });
    }

    /// <summary>Un motivo por campo, sin repetir; «faltan los datos» solo si no hay otro.</summary>
    /// <param name="parametrosDelCuerpo">Nombres de los parámetros que vienen en el cuerpo (dto, request…); sin la lista,
    /// cualquier parámetro en minúscula se toma por el cuerpo.</param>
    public static IReadOnlyList<string> Mensajes(ModelStateDictionary estado, IReadOnlySet<string>? parametrosDelCuerpo = null)
    {
        var lista = new List<string>();
        foreach (var (clave, entrada) in estado)
        {
            foreach (var error in entrada.Errors)
            {
                var texto = Traducir(clave, error.ErrorMessage, error.Exception, parametrosDelCuerpo);
                if (!lista.Contains(texto))
                {
                    lista.Add(texto);
                }
            }
        }

        if (lista.Any(t => t != SinCuerpo))
        {
            lista.Remove(SinCuerpo);
        }

        return lista;
    }

    private static string Traducir(string clave, string? mensaje, Exception? excepcion, IReadOnlySet<string>? parametrosDelCuerpo)
    {
        var campo = Campo(clave);
        mensaje ??= string.Empty;

        if (excepcion is JsonException || mensaje.Contains("could not be converted", StringComparison.OrdinalIgnoreCase))
        {
            return campo.Length == 0 ? SinCuerpo : $"«{campo}» no tiene un formato válido";
        }

        if (MaximoRegex().Match(mensaje) is { Success: true } maximo)
        {
            return $"«{campo}» no puede tener más de {maximo.Groups[1].Value} caracteres";
        }

        if (MinimoRegex().Match(mensaje) is { Success: true } minimo)
        {
            return $"«{campo}» tiene que tener al menos {minimo.Groups[1].Value} caracteres";
        }

        if (mensaje.Contains("must be between", StringComparison.OrdinalIgnoreCase))
        {
            return $"«{campo}» está fuera del rango permitido";
        }

        if (mensaje.Contains("is required", StringComparison.OrdinalIgnoreCase))
        {
            if (campo.Length == 0 || parametrosDelCuerpo?.Contains(campo) == true)
            {
                return SinCuerpo;
            }

            // Sin la lista: el parámetro del cuerpo (dto, request…) va en minúscula; un campo del cuerpo, en mayúscula.
            if (parametrosDelCuerpo is null && char.IsLower(campo[0]) && !campo.Contains('.') && !clave.StartsWith('$'))
            {
                return SinCuerpo;
            }

            return $"Falta «{campo}»";
        }

        if (mensaje.Contains("e-mail", StringComparison.OrdinalIgnoreCase))
        {
            return $"«{campo}» no es un correo válido";
        }

        return campo.Length == 0 ? SinCuerpo : $"«{campo}» no es válido";
    }

    /// <summary>«$.lineas[0].lecturaActual» → «lineas[0].lecturaActual».</summary>
    private static string Campo(string clave) => clave.TrimStart('$').TrimStart('.');

    [GeneratedRegex(@"maximum length of '(\d+)'")]
    private static partial Regex MaximoRegex();

    [GeneratedRegex(@"minimum length of '(\d+)'")]
    private static partial Regex MinimoRegex();
}
