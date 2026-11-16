using GaleriaApi.Domain.Entities;
using GaleriaApi.Domain.Interfaces.Repositories;
using QuestPDF.Drawing;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace GaleriaApi.Application.Services;

/// <summary>
/// Contrato de arrendamiento en PDF con el mismo formato que el contrato Word de la galería:
/// A4, márgenes 2.5 cm laterales / 1.25 cm arriba-abajo, Arial Narrow 13 pt justificado,
/// título centrado subrayado, y firmas en dos bloques: ARRENDADOR a la izquierda y
/// ARRENDATARIO a la derecha.
/// </summary>
public static class PdfGenerator
{
    // Arial Narrow en Windows; Liberation Sans Narrow (métricamente equivalente) en el contenedor Linux
    // (paquete fonts-liberation instalado en el Dockerfile). El resto son respaldos.
    private static readonly string[] Fuentes = ["Arial Narrow", "Liberation Sans Narrow", "Arial", "Liberation Sans", "DejaVu Sans"];

    private const float TamanoCuerpo = 13f;
    private const float TamanoTitulo = 16f;
    private const string LineaFirma  = "----------------------------------------------------";

    // Pie de página: 0.55 cm de alto dentro de un margen inferior de 0.7 cm, así el texto del contrato termina a
    // 1.25 cm del borde, como antes de tener pie.
    private const float MargenInferiorCm = 0.7f;
    private const float AltoPieCm = 0.55f;
    private const float TamanoPie = 8.5f;
    private const string ColorPie = "#444444";

    static PdfGenerator()
    {
        QuestPDF.Settings.License = LicenseType.Community;
        RegistrarArialNarrowWindows();
    }

    /// <summary>
    /// En Windows (entorno de desarrollo) DirectWrite agrupa "Arial Narrow" dentro de la familia "Arial",
    /// por lo que QuestPDF no la encuentra por nombre y cae a Arial (más ancha, una página más).
    /// Registrar los TTF del sistema deja el PDF local igual al del contenedor Linux
    /// (Liberation Sans Narrow, métricamente equivalente). En Linux no hace nada.
    /// </summary>
    private static void RegistrarArialNarrowWindows()
    {
        if (!OperatingSystem.IsWindows()) return;
        try
        {
            var carpeta = Environment.GetFolderPath(Environment.SpecialFolder.Fonts);
            foreach (var archivo in new[] { "ARIALN.TTF", "ARIALNB.TTF", "ARIALNI.TTF", "ARIALNBI.TTF" })
            {
                var ruta = Path.Combine(carpeta, archivo);
                if (!File.Exists(ruta)) continue;
                using var fs = File.OpenRead(ruta);
                FontManager.RegisterFontWithCustomName("Arial Narrow", fs);
            }
        }
        catch
        {
            // Sin la fuente el PDF sigue generándose con Arial; no es motivo para fallar la descarga.
        }
    }

    public static byte[] Generar(ContratoData d, List<ClausulaContrato> clausulas)
        => Construir(d, clausulas).GeneratePdf();

    /// <summary>
    /// Vista previa de la plantilla (sin guardarla) con datos de ejemplo: lleva cruzado «VISTA PREVIA · DATOS DE EJEMPLO»
    /// para que no se confunda con un contrato.
    /// </summary>
    public static byte[] GenerarVistaPrevia(ContratoData ejemplo, List<ClausulaContrato> clausulas)
        => Construir(ejemplo, clausulas, ContratoHelper.EncabezadoContrato(ejemplo), adenda: null, vistaPrevia: true).GeneratePdf();

    /// <summary>La adenda de ampliación de plazo, con el mismo formato que el contrato.</summary>
    public static byte[] GenerarAdenda(ContratoData d, AmpliacionContrato adenda)
        => ConstruirAdenda(d, adenda).GeneratePdf();

    /// <summary>Documento QuestPDF sin renderizar (permite generar PDF o imágenes de prueba).</summary>
    public static Document Construir(ContratoData d, List<ClausulaContrato> clausulas)
        => Construir(d, clausulas, ContratoHelper.EncabezadoContrato(d), adenda: null);

    /// <summary>La adenda sin renderizar (para el PDF o para imágenes de prueba).</summary>
    public static Document ConstruirAdenda(ContratoData d, AmpliacionContrato adenda)
    {
        var datos = ContratoHelper.DatosDeLaAdenda(d, adenda);
        return Construir(datos, PlantillaDefault.ClausulasAdenda(), ContratoHelper.EncabezadoAdenda(datos, adenda), adenda);
    }

    private static Document Construir(ContratoData d, List<ClausulaContrato> clausulas, EncabezadoDocumento encabezado,
        AmpliacionContrato? adenda, bool vistaPrevia = false)
    {
        QuestPDF.Settings.License = LicenseType.Community;

        var (_, idArrendatarioFirma) = ContratoHelper.IdentificacionArrendatario(d);
        var rucArrendador = $"RUC. Nº {d.ArrendadorRuc}";

        return Document.Create(container =>
        {
            container.Page(page =>
            {
                page.Size(PageSizes.A4);
                // Abajo el margen es más chico porque ahí va el pie (iniciales y número de página): el texto termina
                // donde terminaba antes (1.25 cm del borde).
                page.MarginTop(1.25f, Unit.Centimetre);
                page.MarginBottom(MargenInferiorCm, Unit.Centimetre);
                page.MarginHorizontal(2.5f, Unit.Centimetre);
                page.DefaultTextStyle(t => t.FontFamily(Fuentes).FontSize(TamanoCuerpo).LineHeight(1.15f));

                // Cada hoja lleva espacio para las iniciales de las dos partes y «Página N de M»: así no se puede
                // cambiar ni quitar una hoja del contrato firmado sin que se note.
                page.Footer().Height(AltoPieCm, Unit.Centimetre).AlignBottom().Row(pie =>
                {
                    pie.RelativeItem().Text(t =>
                    {
                        t.DefaultTextStyle(x => x.FontSize(TamanoPie).FontColor(ColorPie));
                        t.Span("Iniciales:   ____________   ____________");
                    });
                    pie.RelativeItem().AlignRight().Text(t =>
                    {
                        t.DefaultTextStyle(x => x.FontSize(TamanoPie).FontColor(ColorPie));
                        t.Span("Página ");
                        t.CurrentPageNumber();
                        t.Span(" de ");
                        t.TotalPages();
                    });
                });

                if (vistaPrevia)
                {
                    page.Background().AlignCenter().AlignMiddle().Rotate(-40).Text(t =>
                        t.Span("VISTA PREVIA · DATOS DE EJEMPLO").FontSize(40).Bold().FontColor("#E5E7EB"));
                }

                page.Content().Column(col =>
                {
                    // Título (estilo "Título" del Word: centrado, negrita, subrayado, 16 pt)
                    col.Item().AlignCenter().Text(t =>
                        t.Span(encabezado.Titulo).Bold().Underline().FontSize(TamanoTitulo));

                    col.Item().Height(18);

                    // Introducción: nombres, documentos y roles en negrita, como en el Word
                    col.Item().Text(t =>
                    {
                        t.Justify();
                        foreach (var (texto, negrita) in encabezado.Introduccion)
                        {
                            var span = t.Span(texto);
                            if (negrita) span.Bold();
                        }
                    });

                    col.Item().Height(18);

                    // Cláusulas: número en negrita, cuerpo justificado, una línea en blanco entre cada una
                    void Clausula(IContainer item, ClausulaContrato c)
                    {
                        var cuerpo = ContratoHelper.Resolver(c.Cuerpo, d, adenda);
                        item.PaddingBottom(18).Text(t =>
                        {
                            t.Justify();
                            t.Span($"{c.Numero}.- ").Bold();
                            t.Span(cuerpo);
                        });
                    }

                    foreach (var c in clausulas.Take(Math.Max(0, clausulas.Count - 1)))
                        col.Item().Element(e => Clausula(e, c));

                    // La última cláusula va con las firmas: si no entran juntas en la hoja, pasan juntas a la siguiente.
                    // Antes las firmas podían quedar solas en una hoja aparte, sin nada del contrato encima.
                    col.Item().PreventPageBreak().Column(fin =>
                    {
                        if (clausulas.Count > 0)
                            fin.Item().Element(e => Clausula(e, clausulas[^1]));

                        fin.Item().Height(40);

                        // Firmas: ARRENDADOR a la izquierda, ARRENDATARIO a la derecha, con las medidas de los
                        // cuadros del Word (izquierdo 6.4 cm, separación 1.5 cm, derecho el resto del ancho útil)
                        fin.Item().ShowEntire().Row(row =>
                        {
                            row.ConstantItem(6.4f, Unit.Centimetre).Element(e => BloqueFirma(e, d.ArrendadorNombre, rucArrendador, "EL ARRENDADOR"));
                            row.ConstantItem(1.5f, Unit.Centimetre);
                            row.RelativeItem().Element(e => BloqueFirma(e, d.Nombre, idArrendatarioFirma, "EL ARRENDATARIO"));
                        });
                    });
                });
            });
        });
    }

    private static void BloqueFirma(IContainer container, string nombre, string documento, string rol)
    {
        container.Column(firma =>
        {
            // La línea de guiones ocupa un solo renglón: se recorta al ancho de la columna
            // (con fuentes de respaldo más anchas que Arial Narrow no debe partirse en dos).
            firma.Item().Text(t =>
            {
                t.AlignCenter();
                t.ClampLines(1, "");
                t.Span(LineaFirma).Bold();
            });
            firma.Item().AlignCenter().Text(t => t.Span(nombre).Bold());
            firma.Item().AlignCenter().Text(t => t.Span(documento).Bold());
            firma.Item().AlignCenter().Text(t => t.Span(rol).Bold());
        });
    }
}
