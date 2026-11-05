using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Wordprocessing;
using GaleriaApi.Application.Dtos;
using GaleriaApi.Application.Services;
using GaleriaApi.Domain.Entities;
using Xunit;

namespace GaleriaApi.Tests;

/// <summary>
/// Calidad del contrato impreso y de la plantilla (informe del 05/11/2026): marcadores mal escritos, concordancia de «un
/// mes», pie con iniciales y número de página, firmas que no quedan solas y vista previa con datos de ejemplo.
/// </summary>
public sealed class ContratoPlantillaCalidadTests
{
    private static List<ClausulaDto> Dto(params (string Numero, string Cuerpo)[] c)
        => c.Select(x => new ClausulaDto(x.Numero, x.Cuerpo)).ToList();

    // ── marcadores ──────────────────────────────────────────────────────────────

    [Fact]
    public void PlantillaDeFabrica_SoloUsaMarcadoresConocidos()
    {
        foreach (var c in PlantillaDefault.Clausulas())
            Assert.Empty(ContratoHelper.ProblemasDeMarcadores(c.Cuerpo));
    }

    [Theory]
    [InlineData("Arrienda {{NOMBRES}} la tienda", "{{NOMBRES}}")]
    [InlineData("Arrienda {{nombre}} la tienda", "{{nombre}}")]
    [InlineData("vence el {{ADENDA_FIN_NUEVO}}", "{{ADENDA_FIN_NUEVO}}")]
    [InlineData("Arrienda {NOMBRE}} la tienda", "{NOMBRE}}")]
    [InlineData("Arrienda {{NOMBRE la tienda", "{{NOMBRE")]
    [InlineData("Arrienda {{ NOMBRE }} la tienda", "{{ NOMBRE }}")]
    public void MarcadorMalEscrito_SeDetecta(string texto, string esperado)
    {
        Assert.Contains(esperado, ContratoHelper.ProblemasDeMarcadores(texto));
    }

    [Theory]
    [InlineData("Arrienda {{NOMBRE}} con DNI {{DNI}} la tienda {{PUESTO}}.")]
    [InlineData("El plazo es de {{PLAZO_MESES_NUM}} ({{PLAZO_MESES_TEXTO}}) MESES desde el {{FECHA_INICIO}}.")]
    [InlineData("Sin marcadores.")]
    public void MarcadoresBienEscritos_NoSonProblema(string texto)
    {
        Assert.Empty(ContratoHelper.ProblemasDeMarcadores(texto));
    }

    [Fact]
    public void Guardar_ConMarcadorMalEscrito_SeRechazaConElDetalle()
    {
        var ex = Assert.Throws<ArgumentException>(() =>
            ContratoDocumentoService.ValidarClausulas(Dto(("PRIMERO", "Arrienda {{NOMBRES}} la tienda."))));
        Assert.Contains("PRIMERO", ex.Message);
        Assert.Contains("{{NOMBRES}}", ex.Message);
    }

    [Fact]
    public void Guardar_SinNombre_Repetida_OVacia_SeRechaza()
    {
        Assert.Throws<ArgumentException>(() => ContratoDocumentoService.ValidarClausulas(Dto(("", "Texto."))));
        Assert.Throws<ArgumentException>(() => ContratoDocumentoService.ValidarClausulas(Dto(("PRIMERO", "  "))));
        Assert.Throws<ArgumentException>(() => ContratoDocumentoService.ValidarClausulas(Dto(("PRIMERO", "A."), ("primero", "B."))));
        Assert.Throws<ArgumentException>(() => ContratoDocumentoService.ValidarClausulas([]));
    }

    [Fact]
    public void Guardar_OrdenYCantidadNuevos_SeRespetan()
    {
        var r = ContratoDocumentoService.ValidarClausulas(Dto((" SEGUNDO ", "B."), ("PRIMERO", "A."), ("TERCERO", "C.")));
        Assert.Equal(["SEGUNDO", "PRIMERO", "TERCERO"], r.Select(c => c.Numero));
    }

    // ── textos del contrato ────────────────────────────────────────────────────

    [Theory]
    [InlineData(1, "01 (UN) MES")]
    [InlineData(21, "21 (VEINTIÚN) MESES")]
    [InlineData(31, "31 (TREINTA Y UN) MESES")]
    [InlineData(12, "12 (DOCE) MESES")]
    public void Plazo_ConcuerdaEnSingularYConUn(int meses, string esperado)
    {
        var d = ContratoHelper.DatosDeEjemplo(null) with { NumeroMeses = meses };
        var texto = ContratoHelper.Resolver("plazo de {{PLAZO_MESES_NUM}} ({{PLAZO_MESES_TEXTO}}) MESES forzosos", d);
        Assert.Contains(esperado, texto);
    }

    [Fact]
    public void Setiembre_ComoEnElRestoDelSistema()
    {
        Assert.Equal("01 de Setiembre del 2026", ContratoHelper.FechaLarga(new DateTime(2026, 9, 1)));
    }

    // ── Word: pie y firmas ─────────────────────────────────────────────────────

    [Fact]
    public void Word_TienePieConInicialesYNumeroDePagina()
    {
        var bytes = WordGenerator.Generar(ContratoHelper.DatosDeEjemplo(null), PlantillaDefault.Clausulas());
        using var ms = new MemoryStream(bytes);
        using var doc = WordprocessingDocument.Open(ms, false);
        var pie = Assert.Single(doc.MainDocumentPart!.FooterParts);
        Assert.Contains("Iniciales", pie.Footer!.InnerText);
        var campos = pie.Footer.Descendants<SimpleField>().Select(f => f.Instruction!.Value!.Trim()).ToList();
        Assert.Equal(["PAGE", "NUMPAGES"], campos);
        var sect = doc.MainDocumentPart.Document.Body!.Elements<SectionProperties>().Single();
        Assert.IsType<FooterReference>(sect.FirstChild);
    }

    [Fact]
    public void Word_UltimaClausulaYFirmasVanJuntas()
    {
        var bytes = WordGenerator.Generar(ContratoHelper.DatosDeEjemplo(null), PlantillaDefault.Clausulas());
        using var ms = new MemoryStream(bytes);
        using var doc = WordprocessingDocument.Open(ms, false);
        var body = doc.MainDocumentPart!.Document.Body!;
        var tabla = body.Elements<Table>().Single();
        Assert.NotNull(tabla.Descendants<CantSplit>().FirstOrDefault());
        // Los 5 párrafos antes de la tabla (la última cláusula, su renglón vacío y los 3 de espacio) siguen con la siguiente.
        var antes = tabla.ElementsBefore().OfType<Paragraph>().Reverse().Take(5).ToList();
        Assert.All(antes, p => Assert.NotNull(p.ParagraphProperties?.KeepNext));
        // La penúltima cláusula no: el resto del contrato corre normal.
        var penultima = tabla.ElementsBefore().OfType<Paragraph>().Reverse().Skip(5).First(p => p.InnerText.Length > 0);
        Assert.Null(penultima.ParagraphProperties?.KeepNext);
    }

    // ── PDF ─────────────────────────────────────────────────────────────────────

    [Fact]
    public void VistaPrevia_SeGeneraConDatosDeEjemplo()
    {
        var pdf = PdfGenerator.GenerarVistaPrevia(ContratoHelper.DatosDeEjemplo(null), PlantillaDefault.Clausulas());
        Assert.Equal("%PDF", System.Text.Encoding.ASCII.GetString(pdf, 0, 4));
        Assert.True(pdf.Length > 1000);
    }

    [Fact]
    public void Pdf_ConPlantillaLarga_YUnaSolaClausula_SeGenera()
    {
        var larga = PlantillaDefault.Clausulas();
        larga.Add(new ClausulaContrato { Numero = "DÉCIMO SÉPTIMO", Cuerpo = string.Join(' ', Enumerable.Repeat("Texto largo de prueba.", 400)) });
        Assert.Equal("%PDF", System.Text.Encoding.ASCII.GetString(PdfGenerator.Generar(ContratoHelper.DatosDeEjemplo(null), larga), 0, 4));
        var una = new List<ClausulaContrato> { new() { Numero = "PRIMERO", Cuerpo = "Única cláusula." } };
        Assert.Equal("%PDF", System.Text.Encoding.ASCII.GetString(PdfGenerator.Generar(ContratoHelper.DatosDeEjemplo(null), una), 0, 4));
    }
}

/// <summary>Autoría de cada versión de la plantilla (la editan también los administradores de la galería).</summary>
public sealed class PlantillaAutoriaTests
{
    [Fact]
    public void Autoria_LimpiaLoQueMandaElNavegador()
    {
        var a = ContratoDocumentoService.Autoria(7, "Ana", "AdminGaleria", "190.12.34.56",
            "Mozilla/5.0 (Windows NT 10.0)", "  CAJA\u0007 1  ", "3f2b9c1e-1a2b-4c3d-8e9f-0a1b2c3d4e5f");
        Assert.Equal(7, a.UsuarioId);
        Assert.Equal("CAJA 1", a.EquipoNombre);
        Assert.Equal("3f2b9c1e-1a2b-4c3d-8e9f-0a1b2c3d4e5f", a.EquipoId);
        Assert.Equal("190.12.34.56", a.Ip);
    }

    [Theory]
    [InlineData("corto")]
    [InlineData("<script>alert(1)</script>")]
    [InlineData("id con espacios 12345")]
    public void Autoria_IdentificadorRaro_NoSeGuarda(string id)
    {
        Assert.Null(ContratoDocumentoService.Autoria(1, "x", null, null, null, null, id).EquipoId);
    }

    [Fact]
    public void Autoria_TextosLargos_SeRecortan_YVaciosQuedanNull()
    {
        var a = ContratoDocumentoService.Autoria(null, "", null, " ", new string('x', 900), new string('n', 100), null);
        Assert.Null(a.Usuario);
        Assert.Null(a.Ip);
        Assert.Equal(400, a.Navegador!.Length);
        Assert.Equal(60, a.EquipoNombre!.Length);
    }

    [Fact]
    public void LaPlantilla_LaVeYLaCambiaLaAdministracion()
    {
        var tipo = typeof(GaleriaApi.Api.Controllers.PlantillaContratoController);
        Assert.NotNull(tipo.GetCustomAttributes(typeof(GaleriaApi.Api.Authorization.SoloAdministracionAttribute), false).SingleOrDefault());
        Assert.NotNull(tipo.GetCustomAttributes(typeof(GaleriaApi.Api.Authorization.AccesoLibreAttribute), false).SingleOrDefault());
    }
}
