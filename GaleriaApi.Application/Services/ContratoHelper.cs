using GaleriaApi.Domain.Interfaces.Repositories;

namespace GaleriaApi.Application.Services;

public static class ContratoHelper
{
    private static readonly string[] _meses =
    [
        "", "Enero", "Febrero", "Marzo", "Abril", "Mayo", "Junio",
        "Julio", "Agosto", "Septiembre", "Octubre", "Noviembre", "Diciembre"
    ];

    /// <summary>
    /// Documento de identidad del arrendatario tal como se escribe en el contrato original:
    /// "RUC. Nº 10…" para persona con RUC, "DNI Nº 7…" en caso contrario. El mismo texto se usa
    /// en la introducción y en el bloque de firma.
    /// </summary>
    public static (string Intro, string Firma) IdentificacionArrendatario(ContratoData d)
    {
        var texto = !string.IsNullOrWhiteSpace(d.Ruc)
            ? $"RUC. Nº {d.Ruc.Trim()}"
            : $"DNI Nº {(d.Dni ?? "").Trim()}";
        return (texto, texto);
    }

    // ── resolución de placeholders ───────────────────────────────────────────────
    public static string Resolver(string plantilla, ContratoData d)
    {
        var esDolares = string.Equals(d.Moneda, "DOLARES", StringComparison.OrdinalIgnoreCase)
                     || string.Equals(d.Moneda, "Dólares", StringComparison.OrdinalIgnoreCase);

        var monto    = d.PagoMensual  ?? 0m;
        var meses    = (int)(d.NumeroMeses ?? 0m);
        var inicio   = d.FechaInicio;
        var fin      = d.FechaFin;
        var hoy      = DateTime.Now;

        var montoTexto  = MontoTexto(monto);

        var replacements = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["{{ARRENDADOR_NOMBRE}}"]    = d.ArrendadorNombre,
            ["{{ARRENDADOR_RUC}}"]       = d.ArrendadorRuc ?? "",
            ["{{ARRENDADOR_DIRECCION}}"] = d.ArrendadorDireccion ?? "",
            ["{{ARRENDATARIO_NOMBRE}}"]  = d.Nombre,
            ["{{ARRENDATARIO_DNI}}"]     = d.Dni ?? d.Ruc ?? "",
            ["{{TIENDA_PUESTO}}"]        = d.Puesto,
            ["{{TIENDA_UPE}}"]           = d.Upe ?? d.Puesto,
            ["{{TIENDA_PISO}}"]          = d.PisoNombre ?? "",
            ["{{TIENDA_AREA}}"]          = d.Metraje.HasValue ? $"{d.Metraje:F2}" : "",
            ["{{PLAZO_MESES_NUM}}"]      = meses > 0 ? meses.ToString("D2") : "00",
            ["{{PLAZO_MESES_TEXTO}}"]    = NumeroPalabras(meses).ToUpper(),
            ["{{FECHA_INICIO_DIA}}"]     = inicio.HasValue ? inicio.Value.Day.ToString("D2") : "",
            ["{{FECHA_INICIO_MES}}"]     = inicio.HasValue ? _meses[inicio.Value.Month] : "",
            ["{{FECHA_INICIO_ANNO}}"]    = inicio.HasValue ? inicio.Value.Year.ToString() : "",
            ["{{FECHA_INICIO_ANNO_TEXTO}}"] = inicio.HasValue ? AnnoTexto(inicio.Value.Year) : "",
            ["{{FECHA_FIN_DIA}}"]        = fin.HasValue ? fin.Value.Day.ToString("D2") : "",
            ["{{FECHA_FIN_MES}}"]        = fin.HasValue ? _meses[fin.Value.Month] : "",
            ["{{FECHA_FIN_ANNO}}"]       = fin.HasValue ? fin.Value.Year.ToString() : "",
            ["{{MONEDA_SIMBOLO}}"]       = esDolares ? "USD$" : "S/",
            ["{{MONEDA_NOMBRE}}"]        = esDolares ? "Dólares Americanos" : "Soles",
            ["{{MONTO_NUM}}"]            = $"{monto:N2}",
            ["{{MONTO_TEXTO}}"]          = montoTexto,
            ["{{FECHA_ACTUAL_DIA}}"]     = hoy.Day.ToString("D2"),
            ["{{FECHA_ACTUAL_MES}}"]     = _meses[hoy.Month],
            ["{{FECHA_ACTUAL_ANNO}}"]    = hoy.Year.ToString(),
            ["{{FECHA_ACTUAL_ANNO_TEXTO}}"] = AnnoTexto(hoy.Year),

            // Marcadores cortos (los que muestra la pantalla "Plantilla de contrato"); equivalen a los anteriores.
            ["{{NOMBRE}}"]       = d.Nombre,
            ["{{DNI}}"]          = d.Dni ?? "",
            ["{{RUC}}"]          = d.Ruc ?? "",
            ["{{DIRECCION}}"]    = d.Direccion ?? "",
            ["{{PUESTO}}"]       = d.Puesto,
            ["{{PISO}}"]         = d.PisoNombre ?? "",
            ["{{AREA}}"]         = d.Metraje.HasValue ? $"{d.Metraje:F2}" : "",
            ["{{MONTO}}"]        = $"{monto:N2}",
            ["{{MONEDA}}"]       = esDolares ? "Dólares Americanos" : "Soles",
            ["{{FECHA_INICIO}}"] = inicio.HasValue ? FechaLarga(inicio.Value) : "",
            ["{{FECHA_FIN}}"]    = fin.HasValue    ? FechaLarga(fin.Value)    : "",
            ["{{MESES}}"]        = meses > 0 ? $"{meses:D2} ({NumeroPalabras(meses).ToUpper()})" : "",
        };

        foreach (var (key, value) in replacements)
            plantilla = plantilla.Replace(key, value);

        return plantilla;
    }

    // ── número a palabras (español, enteros hasta 999 999) ──────────────────────
    private static readonly string[] _unidades =
        ["", "uno", "dos", "tres", "cuatro", "cinco", "seis", "siete", "ocho", "nueve",
         "diez", "once", "doce", "trece", "catorce", "quince", "dieciséis", "diecisiete",
         "dieciocho", "diecinueve", "veinte"];

    private static readonly string[] _decenas =
        ["", "", "veinti", "treinta", "cuarenta", "cincuenta", "sesenta", "setenta", "ochenta", "noventa"];

    public static string NumeroPalabras(int n)
    {
        if (n == 0) return "cero";
        if (n < 0)  return "menos " + NumeroPalabras(-n);
        if (n <= 20) return _unidades[n];
        if (n < 30)  return n switch
        {
            22 => "veintidós",
            23 => "veintitrés",
            26 => "veintiséis",
            _  => _decenas[2] + _unidades[n % 10],
        };
        if (n < 100)
        {
            var u = n % 10;
            return _decenas[n / 10] + (u == 0 ? "" : " y " + _unidades[u]);
        }
        if (n == 100) return "cien";
        if (n < 1000)
        {
            var cientos = n / 100;
            var resto   = n % 100;
            var cBase   = cientos == 1 ? "ciento" : cientos switch
            {
                2 => "doscientos", 3 => "trescientos", 4 => "cuatrocientos",
                5 => "quinientos",  6 => "seiscientos", 7 => "setecientos",
                8 => "ochocientos", 9 => "novecientos", _ => ""
            };
            return resto == 0 ? cBase : $"{cBase} {NumeroPalabras(resto)}";
        }
        if (n < 2000)
        {
            var resto = n % 1000;
            return "mil" + (resto == 0 ? "" : " " + NumeroPalabras(resto));
        }
        if (n < 1_000_000)
        {
            var miles = n / 1000;
            var resto = n % 1000;
            return NumeroPalabras(miles) + " mil" + (resto == 0 ? "" : " " + NumeroPalabras(resto));
        }
        return n.ToString();
    }

    // ── fecha larga: 01 de Abril del 2026 ─────────────────────────────────────────
    public static string FechaLarga(DateTime f) => $"{f.Day:D2} de {_meses[f.Month]} del {f.Year}";

    // ── año en letras, como en el contrato original: 2026 → "Dos Mil Veintiséis" ──────
    public static string AnnoTexto(int anno)
    {
        var palabras = NumeroPalabras(anno).Split(' ', StringSplitOptions.RemoveEmptyEntries);
        return string.Join(' ', palabras.Select(p => char.ToUpper(p[0]) + p[1..]));
    }

    // ── importe a texto "Mil y 00/100" (la plantilla añade {{MONEDA_NOMBRE}} después) ──
    public static string MontoTexto(decimal monto)
    {
        var entero   = (int)Math.Truncate(monto);
        var centavos = (int)Math.Round((monto - entero) * 100);
        var texto    = NumeroPalabras(entero);
        texto = char.ToUpper(texto[0]) + texto[1..];
        return $"{texto} y {centavos:D2}/100";
    }
}
