using GaleriaApi.Domain.Entities;
using GaleriaApi.Domain.Interfaces.Repositories;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace GaleriaApi.Application.Services;

public static class PdfGenerator
{
    public static byte[] Generar(ContratoData d, List<ClausulaContrato> clausulas)
    {
        QuestPDF.Settings.License = LicenseType.Community;

        var idArrendatario = !string.IsNullOrWhiteSpace(d.Ruc)
            ? $"RUC. N° {d.Ruc}"
            : $"DNI N° {d.Dni}";

        var intro = $"Conste por el presente documento privado, el Contrato de Arrendamiento que celebran de una parte " +
                    $"{d.ArrendadorNombre} con RUC. N° {d.ArrendadorRuc}, domiciliado en {d.ArrendadorDireccion}, " +
                    $"a quien en adelante se le denominará EL ARRENDADOR y de la otra parte " +
                    $"{d.Nombre} con {idArrendatario}, " +
                    $"con domicilio en {d.Direccion ?? ""}, " +
                    $"a quien se denominará EL ARRENDATARIO, en los términos y condiciones siguientes:";

        return Document.Create(container =>
        {
            container.Page(page =>
            {
                page.Size(PageSizes.A4);
                page.Margin(2, Unit.Centimetre);
                page.DefaultTextStyle(t => t.FontFamily("Arial").FontSize(11).LineHeight(1.4f));

                page.Content().Column(col =>
                {
                    col.Spacing(5);

                    // Título
                    col.Item().AlignCenter().Text(txt =>
                    {
                        txt.Span("CONTRATO DE ARRENDAMIENTO").Bold().FontSize(13).Underline();
                    });

                    col.Item().Height(4);

                    // Introducción
                    col.Item().Text(intro);

                    col.Item().Height(4);

                    // Cláusulas
                    foreach (var c in clausulas)
                    {
                        var cuerpo = ContratoHelper.Resolver(c.Cuerpo, d);
                        col.Item().Text(txt =>
                        {
                            txt.Span($"{c.Numero}.- ").Bold();
                            txt.Span(cuerpo);
                        });
                    }

                    col.Item().Height(20);

                    // Firmas
                    col.Item().Row(row =>
                    {
                        row.RelativeItem().Column(firma =>
                        {
                            firma.Item().AlignCenter().Text("___________________________________");
                            firma.Item().AlignCenter().Text(txt => txt.Span(d.Nombre).Bold());
                            firma.Item().AlignCenter().Text(idArrendatario);
                            firma.Item().AlignCenter().Text(txt => txt.Span("EL ARRENDATARIO").Bold());
                        });
                        row.ConstantItem(30);
                        row.RelativeItem().Column(firma =>
                        {
                            firma.Item().AlignCenter().Text("___________________________________");
                            firma.Item().AlignCenter().Text(txt => txt.Span(d.ArrendadorNombre).Bold());
                            firma.Item().AlignCenter().Text($"RUC N° {d.ArrendadorRuc}");
                            firma.Item().AlignCenter().Text(txt => txt.Span("EL ARRENDADOR").Bold());
                        });
                    });
                });

                page.Footer().AlignCenter().Text(txt =>
                {
                    txt.Span("Página ");
                    txt.CurrentPageNumber();
                    txt.Span(" de ");
                    txt.TotalPages();
                });
            });
        }).GeneratePdf();
    }
}
