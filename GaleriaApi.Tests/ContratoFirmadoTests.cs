using GaleriaApi.Application.Services;
using Xunit;

namespace GaleriaApi.Tests;

/// <summary>
/// El contrato firmado (escaneado) se acepta por su contenido, no por el nombre ni por lo que diga el navegador: un .exe
/// renombrado a .pdf no entra. Y el nombre con que se baja no lleva carpetas ni caracteres que rompan la descarga.
/// </summary>
public sealed class ContratoFirmadoTests
{
    [Theory]
    [InlineData(new byte[] { 0x25, 0x50, 0x44, 0x46, 0x2D, 0x31, 0x2E, 0x37 }, "pdf", "application/pdf")]
    [InlineData(new byte[] { 0xFF, 0xD8, 0xFF, 0xE0, 0x00, 0x10 }, "jpg", "image/jpeg")]
    [InlineData(new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0x00 }, "png", "image/png")]
    [InlineData(new byte[] { 0x52, 0x49, 0x46, 0x46, 0x10, 0x00, 0x00, 0x00, 0x57, 0x45, 0x42, 0x50, 0x56 }, "webp", "image/webp")]
    public void Reconoce_pdf_y_fotos_por_su_contenido(byte[] inicio, string ext, string tipo)
    {
        var r = ContratoDocumentoService.TipoPorContenido(inicio);
        Assert.NotNull(r);
        Assert.Equal(ext, r.Value.Ext);
        Assert.Equal(tipo, r.Value.ContentType);
    }

    [Theory]
    [InlineData(new byte[] { 0x4D, 0x5A, 0x90, 0x00 })]                         // un ejecutable (MZ)
    [InlineData(new byte[] { 0x50, 0x4B, 0x03, 0x04 })]                         // un .zip o un .docx
    [InlineData(new byte[] { 0x3C, 0x73, 0x76, 0x67 })]                         // <svg: puede llevar código
    [InlineData(new byte[] { 0x25, 0x50, 0x44 })]                               // corto
    [InlineData(new byte[] { 0x52, 0x49, 0x46, 0x46, 0, 0, 0, 0, 0x41, 0x56, 0x49, 0x20 })] // RIFF de un video AVI
    public void Rechaza_lo_que_no_es_pdf_ni_foto(byte[] inicio)
        => Assert.Null(ContratoDocumentoService.TipoPorContenido(inicio));

    [Theory]
    [InlineData("contrato 1101.pdf", "pdf", "contrato 1101.pdf")]
    [InlineData(@"C:\Users\caja\Escaneos\firmado.PDF", "pdf", "firmado.pdf")]
    [InlineData("../../etc/passwd", "pdf", "passwd.pdf")]
    [InlineData("hoja1.jpeg", "jpg", "hoja1.jpg")]
    [InlineData("factura.exe", "pdf", "factura.pdf")]
    [InlineData("", "png", "contrato_firmado.png")]
    [InlineData("\"raro\".pdf", "pdf", "raro.pdf")]
    public void El_nombre_de_descarga_queda_limpio_y_con_la_extension_de_lo_que_es(string original, string ext, string esperado)
        => Assert.Equal(esperado, ContratoDocumentoService.LimpiarNombre(original, ext));
}
