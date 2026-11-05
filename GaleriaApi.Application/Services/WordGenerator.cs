using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Wordprocessing;
using GaleriaApi.Domain.Entities;
using GaleriaApi.Domain.Interfaces.Repositories;

namespace GaleriaApi.Application.Services;

/// <summary>
/// Contrato de arrendamiento en Word con el formato del contrato original de la galería:
/// A4, márgenes 2.5 cm laterales / 1.25 cm arriba-abajo, Arial Narrow 13 pt justificado,
/// título centrado subrayado 16 pt, y firmas ARRENDADOR (izquierda) / ARRENDATARIO (derecha).
/// </summary>
public static class WordGenerator
{
    private const int FontSizePt  = 13;               // Arial Narrow 13 pt (sz = 26 medios puntos)
    private const int HalfPts     = FontSizePt * 2;
    private const int TituloHalf  = 16 * 2;
    private const string FontName = "Arial Narrow";
    private const string LineaFirma = "----------------------------------------------------";

    public static byte[] Generar(ContratoData d, List<ClausulaContrato> clausulas)
        => Generar(d, clausulas, ContratoHelper.EncabezadoContrato(d), adenda: null);

    /// <summary>La adenda de ampliación de plazo, con el mismo formato que el contrato.</summary>
    public static byte[] GenerarAdenda(ContratoData d, AmpliacionContrato adenda)
    {
        var datos = ContratoHelper.DatosDeLaAdenda(d, adenda);
        return Generar(datos, PlantillaDefault.ClausulasAdenda(), ContratoHelper.EncabezadoAdenda(datos, adenda), adenda);
    }

    private static byte[] Generar(ContratoData d, List<ClausulaContrato> clausulas, EncabezadoDocumento encabezado, AmpliacionContrato? adenda)
    {
        using var mem = new MemoryStream();
        using (var doc = WordprocessingDocument.Create(mem, WordprocessingDocumentType.Document, true))
        {
            var mainPart = doc.AddMainDocumentPart();
            mainPart.Document = BuildDocument(d, clausulas, encabezado, adenda);

            // Pie de cada hoja: iniciales de las dos partes y «Página N de M» (campos que Word calcula al abrirlo).
            var piePart = mainPart.AddNewPart<FooterPart>();
            piePart.Footer = PieDePagina();
            var sect = mainPart.Document.Body!.Elements<SectionProperties>().Last();
            // El esquema exige que las referencias de encabezado y pie vayan primero dentro de w:sectPr.
            sect.InsertAt(new FooterReference { Type = HeaderFooterValues.Default, Id = mainPart.GetIdOfPart(piePart) }, 0);
        }
        return mem.ToArray();
    }

    /// <summary>Ancho útil de la hoja en twips (A4 menos 2.5 cm a cada lado): ahí va la tabulación del número de página.</summary>
    private const int AnchoUtilTwips = 11906 - 1418 * 2;
    private const int PieHalfPts = 17;   // 8.5 pt

    private static Footer PieDePagina()
    {
        Run Texto(string t) => new(PropiedadesPie(), new Text(t) { Space = SpaceProcessingModeValues.Preserve });
        RunProperties PropiedadesPie()
        {
            var rpr = new RunProperties();
            rpr.Append(new RunFonts { Ascii = FontName, HighAnsi = FontName, ComplexScript = "Arial" });
            rpr.Append(new Color { Val = "444444" });
            rpr.Append(new FontSize { Val = PieHalfPts.ToString() });
            rpr.Append(new FontSizeComplexScript { Val = PieHalfPts.ToString() });
            return rpr;
        }
        SimpleField Campo(string instruccion) => new(new Run(PropiedadesPie(), new Text("1"))) { Instruction = instruccion };

        var ppr = new ParagraphProperties(
            new Tabs(new TabStop { Val = TabStopValues.Right, Position = AnchoUtilTwips }),
            new SpacingBetweenLines { After = "0", Line = "240", LineRule = LineSpacingRuleValues.Auto });
        var p = new Paragraph(ppr,
            Texto("Iniciales:   ____________   ____________"),
            new Run(PropiedadesPie(), new TabChar()),
            Texto("Página "),
            Campo(" PAGE "),
            Texto(" de "),
            Campo(" NUMPAGES "));
        return new Footer(p);
    }

    private static Document BuildDocument(ContratoData d, List<ClausulaContrato> clausulas, EncabezadoDocumento encabezado, AmpliacionContrato? adenda)
    {
        var body = new Body();

        // A4 (11906 x 16838 twips); márgenes: 1.25 cm arriba/abajo (709), 2.5 cm laterales (1418)
        body.Append(new SectionProperties(
            new PageSize   { Width = 11906, Height = 16838 },
            new PageMargin { Top = 709, Right = 1418, Bottom = 709, Left = 1418, Header = 709, Footer = 360, Gutter = 0 }
        ));

        var (_, idArrendatarioFirma) = ContratoHelper.IdentificacionArrendatario(d);
        var rucArrendador = $"RUC. Nº {d.ArrendadorRuc}";

        // ── título ────────────────────────────────────────────────────────────────
        body.InsertBefore(ParrafoRuns(
            [Run(encabezado.Titulo, bold: true, underline: true, halfPts: TituloHalf)],
            centered: true), body.LastChild!);
        body.InsertBefore(ParrafoVacio(), body.LastChild!);

        // ── introducción (nombres, documentos y roles en negrita) ─────────────────
        body.InsertBefore(ParrafoRuns(
            encabezado.Introduccion.Select(p => Run(p.Texto, bold: p.Negrita)).ToArray(),
            justified: true), body.LastChild!);
        body.InsertBefore(ParrafoVacio(), body.LastChild!);

        // ── cláusulas ─────────────────────────────────────────────────────────────
        // La última va «junto con la siguiente» hasta las firmas: Word no deja las firmas solas en una hoja aparte.
        for (var i = 0; i < clausulas.Count; i++)
        {
            var c = clausulas[i];
            var ultima = i == clausulas.Count - 1;
            var cuerpo = ContratoHelper.Resolver(c.Cuerpo, d, adenda);
            body.InsertBefore(ParrafoRuns(
                [Run($"{c.Numero}.- ", bold: true), Run(cuerpo)],
                justified: true, keepNext: ultima), body.LastChild!);
            body.InsertBefore(ParrafoVacio(keepNext: ultima), body.LastChild!);
        }

        // ── firmas ────────────────────────────────────────────────────────────────
        for (var i = 0; i < 3; i++) body.InsertBefore(ParrafoVacio(keepNext: true), body.LastChild!);
        body.InsertBefore(TablaFirmas(d, rucArrendador, idArrendatarioFirma), body.LastChild!);

        return new Document(body);
    }

    // ── helpers ──────────────────────────────────────────────────────────────────

    /// <summary>
    /// Quita los caracteres que el XML del Word no admite (de control, salvo tabulación y saltos): uno copiado y pegado en
    /// el nombre o la dirección hacía fallar al guardar el contrato (F-15 del CODIGO 123).
    /// </summary>
    private static string TextoXml(string? texto)
        => string.IsNullOrEmpty(texto)
            ? texto ?? string.Empty
            : new string(texto.Where(c => c is '\t' or '\n' or '\r' || (c >= ' ' && c != '\uFFFE' && c != '\uFFFF')).ToArray());

    private static Run Run(string text, bool bold = false, bool underline = false, int? halfPts = null)
    {
        // El esquema OOXML exige este orden dentro de w:rPr: rFonts, b, sz, szCs, u.
        // Si se altera, Word abre el archivo con el aviso de "contenido ilegible".
        var rpr = new RunProperties();
        rpr.Append(new RunFonts { Ascii = FontName, HighAnsi = FontName, ComplexScript = "Arial" });
        if (bold)      rpr.Append(new Bold());
        rpr.Append(new FontSize { Val = (halfPts ?? HalfPts).ToString() });
        rpr.Append(new FontSizeComplexScript { Val = (halfPts ?? HalfPts).ToString() });
        if (underline) rpr.Append(new Underline { Val = UnderlineValues.Single });
        return new Run(rpr, new Text(TextoXml(text)) { Space = SpaceProcessingModeValues.Preserve });
    }

    private static Paragraph ParrafoRuns(Run[] runs, bool centered = false, bool justified = false, int spacingAfter = 200, bool keepNext = false)
    {
        // Orden exigido por el esquema dentro de w:pPr: keepNext, spacing y después jc.
        var ppr = new ParagraphProperties();
        if (keepNext) ppr.Append(new KeepNext());
        ppr.Append(new SpacingBetweenLines { After = spacingAfter.ToString(), Line = "276", LineRule = LineSpacingRuleValues.Auto });
        if (centered)       ppr.Append(new Justification { Val = JustificationValues.Center });
        else if (justified) ppr.Append(new Justification { Val = JustificationValues.Both });

        var p = new Paragraph(ppr);
        foreach (var r in runs) p.Append(r);
        return p;
    }

    private static Paragraph ParrafoVacio(bool keepNext = false)
    {
        var ppr = new ParagraphProperties();
        if (keepNext) ppr.Append(new KeepNext());
        ppr.Append(new SpacingBetweenLines { After = "0", Line = "276", LineRule = LineSpacingRuleValues.Auto });
        return new Paragraph(ppr, Run(""));
    }

    private static Table TablaFirmas(ContratoData d, string rucArrendador, string idArrendatarioFirma)
    {
        // Izquierda: EL ARRENDADOR (40 %). Derecha: EL ARRENDATARIO (60 %), como los cuadros del contrato original.
        var celIzq = CeldaFirma(d.ArrendadorNombre, rucArrendador, "EL ARRENDADOR", 3630);
        var celDer = CeldaFirma(d.Nombre, idArrendatarioFirma, "EL ARRENDATARIO", 5440);

        return new Table(
            new TableProperties(
                new TableWidth { Type = TableWidthUnitValues.Pct, Width = "5000" },
                new TableBorders(   // orden del esquema: top, left, bottom, right, insideH, insideV
                    new TopBorder    { Val = BorderValues.None },
                    new LeftBorder   { Val = BorderValues.None },
                    new BottomBorder { Val = BorderValues.None },
                    new RightBorder  { Val = BorderValues.None },
                    new InsideHorizontalBorder { Val = BorderValues.None },
                    new InsideVerticalBorder   { Val = BorderValues.None }
                )
            ),
            new TableGrid(
                new GridColumn { Width = "3630" },
                new GridColumn { Width = "5440" }
            ),
            // La fila de las firmas no se parte entre dos hojas.
            new TableRow(new TableRowProperties(new CantSplit()), celIzq, celDer)
        );
    }

    private static TableCell CeldaFirma(string nombre, string documento, string rol, int anchoTwips)
    {
        Paragraph Centrado(string t) =>
            new(new ParagraphProperties(
                    new KeepNext(),
                    new SpacingBetweenLines { After = "0", Line = "276", LineRule = LineSpacingRuleValues.Auto },
                    new Justification { Val = JustificationValues.Center }),
                Run(t, bold: true));

        return new TableCell(
            new TableCellProperties(new TableCellWidth { Type = TableWidthUnitValues.Dxa, Width = anchoTwips.ToString() }),
            Centrado(LineaFirma),
            Centrado(nombre),
            Centrado(documento),
            Centrado(rol)
        );
    }
}
