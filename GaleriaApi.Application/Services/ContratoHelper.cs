using GaleriaApi.Domain.Entities;
using GaleriaApi.Domain.Interfaces.Repositories;
using GaleriaApi.Domain.Services;
using System.Text.RegularExpressions;

namespace GaleriaApi.Application.Services;

/// <summary>Título y párrafo de apertura del documento (contrato o adenda); las partes van en negrita.</summary>
public sealed record EncabezadoDocumento(string Titulo, IReadOnlyList<(string Texto, bool Negrita)> Introduccion);

public static class ContratoHelper
{
    private static readonly string[] _meses =
    [
        "", "Enero", "Febrero", "Marzo", "Abril", "Mayo", "Junio",
        "Julio", "Agosto", "Setiembre", "Octubre", "Noviembre", "Diciembre"
    ];

    /// <summary>
    /// Documento de identidad del arrendatario tal como se escribe en el contrato original:
    /// "RUC. Nº 10…" para persona con RUC, "DNI Nº 7…" en caso contrario. El mismo texto se usa
    /// en la introducción y en el bloque de firma.
    /// </summary>
    public static (string Intro, string Firma) IdentificacionArrendatario(ContratoData d)
    {
        // Sin documento queda la línea para escribirlo a mano: antes salía «con DNI Nº ,».
        var texto = !string.IsNullOrWhiteSpace(d.Ruc)
            ? $"RUC. Nº {d.Ruc.Trim()}"
            : $"DNI Nº {(string.IsNullOrWhiteSpace(d.Dni) ? LineaParaLlenar : d.Dni.Trim())}";
        return (texto, texto);
    }

    /// <summary>Espacio para completar a mano un dato que el contrato no tiene (documento, domicilio).</summary>
    public const string LineaParaLlenar = "____________________";

    /// <summary>Encabezado del contrato de arrendamiento, como el contrato original de la galería.</summary>
    public static EncabezadoDocumento EncabezadoContrato(ContratoData d) => new(
        "CONTRATO DE ARRENDAMIENTO",
        [("Conste por el presente documento privado, el Contrato de Arrendamiento que celebran de una parte ", false),
         .. Partes(d)]);

    /// <summary>
    /// Encabezado de la adenda de ampliación de plazo: mismo formato y mismas partes que el contrato, con el número
    /// de adenda y la tienda.
    /// </summary>
    public static EncabezadoDocumento EncabezadoAdenda(ContratoData d, AmpliacionContrato a) => new(
        $"ADENDA Nº {a.Numero} AL CONTRATO DE ARRENDAMIENTO",
        [($"Conste por el presente documento privado, la Adenda Nº {a.Numero} de ampliación de plazo del Contrato de " +
          $"Arrendamiento de la Tienda {d.Puesto}{(a.Reg is { } reg ? $" (Reg {reg})" : string.Empty)}, que celebran de una parte ", false),
         .. Partes(d)]);

    private static (string Texto, bool Negrita)[] Partes(ContratoData d)
    {
        var (idArrendatario, _) = IdentificacionArrendatario(d);
        return
        [
            ($"{d.ArrendadorNombre} con RUC. Nº {d.ArrendadorRuc},", true),
            ($" domiciliado en {d.ArrendadorDireccion ?? ""}, a quien en adelante se le denominará ", false),
            ("EL ARRENDADOR", true),
            (" y de la otra parte ", false),
            ($"{d.Nombre} con {idArrendatario},", true),
            ($" con domicilio en {(string.IsNullOrWhiteSpace(d.Direccion) ? LineaParaLlenar : d.Direccion.Trim())}, a quien se denominará ", false),
            ("EL ARRENDATARIO,", true),
            (" en los términos y condiciones siguientes:", false),
        ];
    }

    /// <summary>
    /// Los datos con que se imprime la adenda: los del contrato, con el pago mensual y la moneda acordados para
    /// los meses que se agregan.
    /// </summary>
    public static ContratoData DatosDeLaAdenda(ContratoData d, AmpliacionContrato a)
        => d with { PagoMensual = a.PagoMensual, Moneda = string.IsNullOrWhiteSpace(a.Moneda) ? d.Moneda : a.Moneda };

    // ── resolución de placeholders ───────────────────────────────────────────────
    public static string Resolver(string plantilla, ContratoData d, AmpliacionContrato? adenda = null)
    {
        foreach (var (key, value) in Reemplazos(d, adenda))
            plantilla = plantilla.Replace(key, value);

        return Concordar(plantilla);
    }

    /// <summary>
    /// Concordancia del plazo cuando es de un mes: la plantilla dice «{{PLAZO_MESES_NUM}} ({{PLAZO_MESES_TEXTO}}) MESES» y
    /// con 1 salía «01 (UNO) MESES»; con 21, «(VEINTIUNO) MESES».
    /// </summary>
    private static string Concordar(string texto)
    {
        texto = Regex.Replace(texto, @"\b(0?1) \(UNO\) MESES\b", "$1 (UN) MES");
        texto = Regex.Replace(texto, @"\(UNO\) MESES\b", "(UN) MES");
        texto = Regex.Replace(texto, @"\b(?<n>\d+) \((?<p>[^()]*?)UNO\) MESES\b",
            m => $"{m.Groups["n"].Value} ({m.Groups["p"].Value}{(m.Groups["p"].Value.EndsWith("VEINTI") ? "ÚN" : "UN")}) MESES");
        return texto;
    }

    /// <summary>Los marcadores que se pueden escribir en la plantilla del contrato (con sus llaves).</summary>
    // Perezoso: los campos estáticos de los números en palabras se inicializan más abajo en el archivo.
    public static IReadOnlySet<string> MarcadoresContrato => _marcadoresContrato.Value;
    private static readonly Lazy<HashSet<string>> _marcadoresContrato =
        new(() => new HashSet<string>(Reemplazos(DatosDeEjemplo(null), null).Keys, StringComparer.Ordinal));

    /// <summary>
    /// Lo que en un texto de la plantilla no es un marcador conocido: un marcador mal escrito ({{NOMBRES}}), uno de la
    /// adenda, o llaves sueltas ({NOMBRE}}, {{NOMBRE). Sin este control se guardaban y salían impresos tal cual en el contrato.
    /// </summary>
    public static IReadOnlyList<string> ProblemasDeMarcadores(string? texto)
    {
        if (string.IsNullOrEmpty(texto)) return [];
        var problemas = new List<string>();
        var resto = Regex.Replace(texto, @"\{\{[^{}]*\}\}", m =>
        {
            if (!MarcadoresContrato.Contains(m.Value)) problemas.Add(m.Value);
            return " ";
        });
        foreach (Match m in Regex.Matches(resto, @"\S{0,25}[{}]+\S{0,25}"))
            problemas.Add(m.Value);
        return problemas.Distinct(StringComparer.Ordinal).ToList();
    }

    /// <summary>
    /// Datos inventados para la vista previa de la plantilla: se ve cómo queda el contrato sin tocar uno real. El arrendador
    /// es la galería (si se conoce); el arrendatario y la tienda dicen que son de ejemplo.
    /// </summary>
    public static ContratoData DatosDeEjemplo(GaleriaApi.Domain.Entities.Auth.Empresa? empresa)
    {
        var hoy = HoraPeru.Ahora().Date;
        var inicio = new DateTime(hoy.Year, hoy.Month, 1).AddMonths(1);
        return new ContratoData(
            PadronId: 0,
            Puesto: "101",
            Nombre: "NOMBRE DEL ARRENDATARIO (EJEMPLO)",
            Dni: "12345678",
            Ruc: null,
            Direccion: "Av. Ejemplo 123, Lima",
            Metraje: 12.5m,
            PagoMensual: 1500m,
            NumeroMeses: 12,
            FechaInicio: inicio,
            FechaFin: inicio.AddMonths(12).AddDays(-1),
            Moneda: "SOLES",
            Upe: "101",
            PisoNombre: "PRIMER PISO",
            ArrendadorNombre: string.IsNullOrWhiteSpace(empresa?.RazonSocial) ? (empresa?.NombreComercial ?? "RAZÓN SOCIAL DE LA GALERÍA") : empresa!.RazonSocial,
            ArrendadorRuc: empresa?.Ruc ?? "20123456789",
            ArrendadorDireccion: empresa?.Direccion ?? "Dirección de la galería");
    }

    private static Dictionary<string, string> Reemplazos(ContratoData d, AmpliacionContrato? adenda)
    {
        var esDolares = Monedas.EsDolares(d.Moneda);

        var monto    = d.PagoMensual  ?? 0m;
        var meses    = (int)(d.NumeroMeses ?? 0m);
        var inicio   = d.FechaInicio;
        var fin      = d.FechaFin;
        // La fecha de Lima: el servidor corre en UTC y desde las 19:00 daba la de mañana.
        var hoy      = HoraPeru.Ahora();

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

        // Adenda de ampliación de plazo: el fin que tenía el contrato, el nuevo, los meses agregados y el plazo total.
        if (adenda is not null)
        {
            var total = adenda.MesesAnteriores + adenda.MesesAgregados;
            replacements["{{ADENDA_NUMERO}}"]            = adenda.Numero.ToString();
            replacements["{{ADENDA_FIN_ANTERIOR}}"]      = FechaLarga(adenda.FechaFinAnterior);
            replacements["{{ADENDA_FIN_NUEVO}}"]         = FechaLarga(adenda.FechaFinNueva);
            replacements["{{ADENDA_MESES_NUM}}"]         = adenda.MesesAgregados.ToString("D2");
            replacements["{{ADENDA_MESES_TEXTO}}"]       = NumeroPalabras(adenda.MesesAgregados).ToUpper();
            replacements["{{ADENDA_PLAZO_TOTAL_NUM}}"]   = total.ToString("D2");
            replacements["{{ADENDA_PLAZO_TOTAL_TEXTO}}"] = NumeroPalabras(total).ToUpper();
            replacements["{{ADENDA_FECHA}}"]             = FechaLarga(HoraPeru.Ahora(adenda.FechaRegistroUtc));
        }

        return replacements;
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
        // Al céntimo antes de separar: 10,995 era «diez y 100/100» (B-19 del CODIGO 123).
        monto = Math.Round(monto, 2, MidpointRounding.AwayFromZero);
        var entero   = (int)Math.Truncate(monto);
        var centavos = (int)((monto - entero) * 100);
        var texto    = NumeroPalabras(entero);
        texto = char.ToUpper(texto[0]) + texto[1..];
        return $"{texto} y {centavos:D2}/100";
    }
}
