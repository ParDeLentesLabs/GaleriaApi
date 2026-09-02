using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Wordprocessing;
using GaleriaApi.Domain.Entities;
using GaleriaApi.Domain.Interfaces.Repositories;

namespace GaleriaApi.Application.Services;

public static class WordGenerator
{
    private const int FontSizePt  = 11;       // 11pt = 22 half-points
    private const int HalfPts     = FontSizePt * 2;
    private const string FontName = "Arial";

    public static byte[] Generar(ContratoData d, List<ClausulaContrato> clausulas)
    {
        using var mem = new MemoryStream();
        using (var doc = WordprocessingDocument.Create(mem, WordprocessingDocumentType.Document, true))
        {
            var mainPart = doc.AddMainDocumentPart();
            mainPart.Document = BuildDocument(d, clausulas);
        }
        return mem.ToArray();
    }

    private static Document BuildDocument(ContratoData d, List<ClausulaContrato> clausulas)
    {
        var body = new Body();

        // Márgenes de página (3 cm ≈ 1701 twips)
        body.Append(new SectionProperties(
            new PageMargin { Top = 1134, Right = 1134, Bottom = 1134, Left = 1134, Header = 720, Footer = 720 }
        ));

        // ── encabezado ────────────────────────────────────────────────────────────
        body.InsertBefore(Parrafo("CONTRATO DE ARRENDAMIENTO",
            bold: true, centered: true, fontSize: 14, underline: true), body.LastChild!);

        body.InsertBefore(ParrafoVacio(), body.LastChild!);

        // Introducción con datos de las partes
        var esDolares = string.Equals(d.Moneda, "DOLARES", StringComparison.OrdinalIgnoreCase)
                     || string.Equals(d.Moneda, "Dólares", StringComparison.OrdinalIgnoreCase);

        var idArrendatario = !string.IsNullOrWhiteSpace(d.Ruc)
            ? $"RUC. N° {d.Ruc}"
            : $"DNI N° {d.Dni}";

        var intro = $"Conste por el presente documento privado, el Contrato de Arrendamiento que celebran de una parte " +
                    $"{d.ArrendadorNombre} con RUC. N° {d.ArrendadorRuc}, domiciliado en {d.ArrendadorDireccion}, " +
                    $"a quien en adelante se le denominará EL ARRENDADOR y de la otra parte " +
                    $"{d.Nombre} con {idArrendatario}, " +
                    $"con domicilio en {d.Direccion ?? ""}, " +
                    $"a quien se denominará EL ARRENDATARIO, en los términos y condiciones siguientes:";

        body.InsertBefore(Parrafo(intro, justified: true), body.LastChild!);
        body.InsertBefore(ParrafoVacio(), body.LastChild!);

        // ── cláusulas ─────────────────────────────────────────────────────────────
        foreach (var c in clausulas)
        {
            var cuerpo = ContratoHelper.Resolver(c.Cuerpo, d);
            body.InsertBefore(ClausulaParrafo(c.Numero + ".- ", cuerpo), body.LastChild!);
            body.InsertBefore(ParrafoVacio(), body.LastChild!);
        }

        // ── firmas ────────────────────────────────────────────────────────────────
        body.InsertBefore(TablaFirmas(d), body.LastChild!);

        return new Document(body);
    }

    // ── helpers ──────────────────────────────────────────────────────────────────

    private static Paragraph Parrafo(string text, bool bold = false, bool centered = false,
        bool justified = false, int? fontSize = null, bool underline = false)
    {
        var sz = (fontSize ?? FontSizePt) * 2;
        var rpr = new RunProperties();
        rpr.Append(new RunFonts { Ascii = FontName, HighAnsi = FontName });
        rpr.Append(new FontSize { Val = sz.ToString() });
        if (bold)      rpr.Append(new Bold());
        if (underline) rpr.Append(new Underline { Val = UnderlineValues.Single });

        var ppr = new ParagraphProperties();
        if (centered)  ppr.Append(new Justification { Val = JustificationValues.Center });
        else if (justified) ppr.Append(new Justification { Val = JustificationValues.Both });
        ppr.Append(new SpacingBetweenLines { After = "100", Line = "276", LineRule = LineSpacingRuleValues.Auto });

        return new Paragraph(ppr, new Run(rpr, new Text(text) { Space = SpaceProcessingModeValues.Preserve }));
    }

    private static Paragraph ClausulaParrafo(string numero, string cuerpo)
    {
        var ppr = new ParagraphProperties(
            new Justification { Val = JustificationValues.Both },
            new SpacingBetweenLines { After = "100", Line = "276", LineRule = LineSpacingRuleValues.Auto }
        );

        // Número en negrita
        var rprNum = new RunProperties(
            new RunFonts { Ascii = FontName, HighAnsi = FontName },
            new FontSize { Val = HalfPts.ToString() },
            new Bold()
        );

        // Cuerpo normal
        var rprBody = new RunProperties(
            new RunFonts { Ascii = FontName, HighAnsi = FontName },
            new FontSize { Val = HalfPts.ToString() }
        );

        return new Paragraph(
            ppr,
            new Run(rprNum,  new Text(numero)  { Space = SpaceProcessingModeValues.Preserve }),
            new Run(rprBody, new Text(cuerpo)  { Space = SpaceProcessingModeValues.Preserve })
        );
    }

    private static Paragraph ParrafoVacio()
    {
        var rpr = new RunProperties(
            new RunFonts { Ascii = FontName, HighAnsi = FontName },
            new FontSize { Val = HalfPts.ToString() }
        );
        var ppr = new ParagraphProperties(
            new SpacingBetweenLines { After = "0" }
        );
        return new Paragraph(ppr, new Run(rpr, new Text("") { Space = SpaceProcessingModeValues.Preserve }));
    }

    private static Table TablaFirmas(ContratoData d)
    {
        var idArrendatario = !string.IsNullOrWhiteSpace(d.Ruc)
            ? $"RUC N° {d.Ruc}"
            : $"DNI N° {d.Dni}";

        var celLeft  = CeldaFirma(d.Nombre, idArrendatario, "EL ARRENDATARIO");
        var celRight = CeldaFirma(d.ArrendadorNombre, $"RUC N° {d.ArrendadorRuc}", "EL ARRENDADOR");

        return new Table(
            new TableProperties(
                new TableWidth { Type = TableWidthUnitValues.Pct, Width = "5000" },
                new TableBorders(
                    new TopBorder    { Val = BorderValues.None },
                    new BottomBorder { Val = BorderValues.None },
                    new LeftBorder   { Val = BorderValues.None },
                    new RightBorder  { Val = BorderValues.None },
                    new InsideHorizontalBorder { Val = BorderValues.None },
                    new InsideVerticalBorder   { Val = BorderValues.None }
                )
            ),
            new TableGrid(
                new GridColumn { Width = "4500" },
                new GridColumn { Width = "4500" }
            ),
            new TableRow(celLeft, celRight)
        );
    }

    private static TableCell CeldaFirma(string nombre, string id, string rol)
    {
        var linea    = "___________________________________";
        var rpr      = () => new RunProperties(
            new RunFonts { Ascii = FontName, HighAnsi = FontName },
            new FontSize { Val = HalfPts.ToString() }
        );
        var rprBold  = () => { var r = rpr(); r.Append(new Bold()); return r; };
        var ppr      = () => new ParagraphProperties(new Justification { Val = JustificationValues.Center });
        var parrafo  = (string t, bool bold) => new Paragraph(ppr(), new Run(bold ? rprBold() : rpr(), new Text(t)));

        return new TableCell(
            new TableCellProperties(new TableCellWidth { Type = TableWidthUnitValues.Auto }),
            parrafo("", false),
            parrafo(linea, false),
            parrafo(nombre, true),
            parrafo(id, false),
            parrafo(rol, true)
        );
    }
}
