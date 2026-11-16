using GaleriaApi.Application.Dtos.Auth;
using GaleriaApi.Application.Services.Auth;
using GaleriaApi.Domain.Interfaces.Repositories.Auth;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace GaleriaApi.Tests;

/// <summary>
/// Accesos → Galerías: el SuperAdmin cambia solo la dirección, el teléfono y la foto de una galería; nadie más puede, cada
/// cambio queda en la auditoría y la foto solo se le muestra a quien puede entrar a esa galería.
/// </summary>
public sealed class GaleriasServiceTests : IDisposable
{
    /// <summary>Un JPG de 1×1 con su estructura completa: inicio, APP0, cabecera SOF0 con las medidas y fin (FFD9).</summary>
    private static readonly byte[] Jpg =
    [
        0xFF, 0xD8,
        0xFF, 0xE0, 0x00, 0x10, 0x4A, 0x46, 0x49, 0x46, 0x00, 0x01, 0x01, 0x00, 0x00, 0x01, 0x00, 0x01, 0x00, 0x00,
        0xFF, 0xC0, 0x00, 0x11, 0x08, 0x00, 0x01, 0x00, 0x01, 0x03, 0x01, 0x22, 0x00, 0x02, 0x11, 0x01, 0x03, 0x11, 0x01,
        0xFF, 0xD9,
    ];

    /// <summary>El PNG de 1×1 de siempre (67 bytes): firma, IHDR, IDAT e IEND.</summary>
    private static readonly byte[] Png = Convert.FromHexString(
        "89504E470D0A1A0A0000000D4948445200000001000000010806000000" + "1F15C4890000000A49444154789C63000100000500010D0A2DB4" + "0000000049454E44AE426082");
    private static readonly ActorAccesos Super = new(1, EsSuperAdmin: true);
    private static readonly ActorAccesos Admin = new(2, EsSuperAdmin: false);

    private readonly string _raiz = Path.Combine(Path.GetTempPath(), "galerias-pruebas-" + Guid.NewGuid().ToString("N"));
    private readonly EmpresasEnMemoria _empresas = new();
    private readonly DatosEnMemoria _datos;
    private readonly AuditoriaEnMemoria _auditoria = new();
    private readonly GaleriasService _svc;

    public GaleriasServiceTests()
    {
        _empresas.Agregar(3);
        _empresas.Empresas[3].NombreComercial = "Galeria Exportadores";
        _empresas.Empresas[3].Direccion = "Av. Larco 123, Miraflores";
        _empresas.Empresas[3].Telefono = "01-712-1001";
        _empresas.Agregar(4, activa: false);
        _empresas.Dar(2, 3);
        _datos = new DatosEnMemoria(_empresas);
        Directory.CreateDirectory(_raiz);
        _svc = new GaleriasService(_empresas, _datos, _auditoria, new Entorno(_raiz),
            new ConfigurationBuilder().Build(), NullLogger<GaleriasService>.Instance);
    }

    public void Dispose()
    {
        try { Directory.Delete(_raiz, recursive: true); } catch (IOException) { }
    }

    [Theory]
    [InlineData("Av. Larco 123", null, true)]
    [InlineData("  Av.   Larco   123  ", "  01-712-1001 ", true)]
    [InlineData("Av. Larco 123", "+51 987 654 321", true)]
    [InlineData("Av. Larco 123", "(01) 712-1001 / 712-1002", true)]
    [InlineData("", "01-712-1001", false)]
    [InlineData("Av.", null, false)]
    [InlineData("Av. <script>", null, false)]
    [InlineData("Av. Larco 123", "llamar al 712", false)]
    [InlineData("Av. Larco 123", "12345", false)]
    public void Valida_direccion_obligatoria_y_telefono_con_numeros(string direccion, string? telefono, bool vale)
    {
        var (_, _, error) = GaleriasService.Validar(direccion, telefono);
        Assert.Equal(vale, error is null);
    }

    [Fact]
    public void Limpia_espacios_y_deja_el_telefono_vacio_como_null()
    {
        var (dir, tel, error) = GaleriasService.Validar("  Av.   Larco   123  ", "   ");
        Assert.Null(error);
        Assert.Equal("Av. Larco 123", dir);
        Assert.Null(tel);
    }

    [Fact]
    public async Task Solo_el_SuperAdmin_cambia_datos_o_foto()
    {
        var datos = await _svc.ActualizarDatosAsync(3, new ActualizarGaleriaRequestDto { Direccion = "Av. Nueva 456" }, Admin);
        var foto = await _svc.SubirFotoAsync(3, new MemoryStream(Jpg), Jpg.Length, Admin);
        var quitar = await _svc.QuitarFotoAsync(3, Admin);
        var lista = await _svc.ListarAsync(Admin);

        Assert.All(new[] { datos.Codigo, foto.Codigo, quitar.Codigo, lista.Codigo }, c => Assert.Equal(CodigosApiResponse.SinAlcance, c));
        Assert.Equal("Av. Larco 123, Miraflores", _empresas.Empresas[3].Direccion);
        Assert.Empty(_auditoria.Filas);
    }

    [Fact]
    public async Task Cambia_direccion_y_telefono_y_lo_anota_con_lo_que_habia()
    {
        var r = await _svc.ActualizarDatosAsync(3, new ActualizarGaleriaRequestDto { Direccion = "Jr. Gamarra 700, La Victoria", Telefono = "01-999-0000" }, Super);

        Assert.True(r.Success);
        Assert.Equal("Jr. Gamarra 700, La Victoria", _empresas.Empresas[3].Direccion);
        Assert.Equal("01-999-0000", _empresas.Empresas[3].Telefono);
        var fila = Assert.Single(_auditoria.Filas);
        Assert.Equal("GALERIA_DATOS_ACTUALIZADOS", fila.Accion);
        Assert.Contains("Av. Larco 123, Miraflores", fila.Detalle);
        Assert.Contains("01-712-1001", fila.Detalle);
    }

    [Fact]
    public async Task Sin_cambios_no_guarda_ni_anota()
    {
        var r = await _svc.ActualizarDatosAsync(3, new ActualizarGaleriaRequestDto { Direccion = "Av. Larco 123, Miraflores", Telefono = "01-712-1001" }, Super);

        Assert.True(r.Success);
        Assert.Equal(0, _datos.Escrituras);
        Assert.Empty(_auditoria.Filas);
    }

    [Fact]
    public async Task No_toca_una_galeria_inactiva()
    {
        var r = await _svc.ActualizarDatosAsync(4, new ActualizarGaleriaRequestDto { Direccion = "Av. Nueva 456" }, Super);
        Assert.False(r.Success);
        Assert.Equal(0, _datos.Escrituras);
    }

    [Fact]
    public async Task Sube_la_foto_y_la_muestra_solo_a_quien_entra_a_la_galeria()
    {
        var r = await _svc.SubirFotoAsync(3, new MemoryStream(Jpg), Jpg.Length, Super);

        Assert.True(r.Success);
        var logo = _empresas.Empresas[3].Logo;
        Assert.True(FotoGaleria.EsRutaPropia(3, logo));
        Assert.True(File.Exists(Path.Combine(_raiz, "uploads", logo!.Replace('/', Path.DirectorySeparatorChar))));
        Assert.StartsWith("/api/auth/galerias/3/foto?v=", r.Data!.Logo);
        Assert.Equal("GALERIA_FOTO_ACTUALIZADA", Assert.Single(_auditoria.Filas).Accion);

        var delAdmin = await _svc.AbrirFotoAsync(3, Admin);
        Assert.Equal("image/jpeg", delAdmin!.Value.ContentType);
        Assert.Equal(Jpg, delAdmin.Value.Contenido);
        Assert.Null(await _svc.AbrirFotoAsync(3, new ActorAccesos(99, EsSuperAdmin: false)));
    }

    [Fact]
    public async Task Rechaza_lo_que_no_es_foto_aunque_se_llame_jpg()
    {
        var pdf = new byte[] { 0x25, 0x50, 0x44, 0x46, 0x2D, 0x31 };
        var exe = new byte[] { 0x4D, 0x5A, 0x90, 0x00 };

        Assert.False((await _svc.SubirFotoAsync(3, new MemoryStream(pdf), pdf.Length, Super)).Success);
        Assert.False((await _svc.SubirFotoAsync(3, new MemoryStream(exe), exe.Length, Super)).Success);
        Assert.False((await _svc.SubirFotoAsync(3, new MemoryStream(Jpg), FotoGaleria.TamanioMaximoBytes + 1L, Super)).Success);
        Assert.Null(_empresas.Empresas[3].Logo);
        Assert.Empty(_auditoria.Filas);
    }

    [Fact]
    public async Task Acepta_un_png_entero()
    {
        var r = await _svc.SubirFotoAsync(3, new MemoryStream(Png), Png.Length, Super);
        Assert.True(r.Success, r.Message);
        Assert.Equal((1, 1), FotoGaleria.Medidas(Png, "png"));
    }

    /// <summary>B-64 (8.º QA): con solo la firma se aceptaba un archivo roto y la tarjeta quedaba con la imagen rota.</summary>
    [Fact]
    public async Task Rechaza_una_foto_que_solo_tiene_la_firma_o_esta_cortada()
    {
        var soloFirmaPng = Png[..8].Concat(new byte[30]).ToArray();
        var pngCortado = Png[..^12];                                        // sin el bloque IEND
        var jpgSinFin = Jpg[..^2];                                          // sin FFD9
        var jpgSinMedidas = Jpg[..20].Concat(new byte[] { 0xFF, 0xD9 }).ToArray(); // sin SOF
        foreach (var malo in new[] { soloFirmaPng, pngCortado, jpgSinFin, jpgSinMedidas })
        {
            var r = await _svc.SubirFotoAsync(3, new MemoryStream(malo), malo.Length, Super);
            Assert.False(r.Success);
            Assert.Contains("incompleta o dañada", r.Message);
        }
        Assert.Null(_empresas.Empresas[3].Logo);
        Assert.Empty(_auditoria.Filas);
    }

    [Theory]
    [InlineData(0, 1)]
    [InlineData(1, 0)]
    [InlineData(10_001, 10)]
    public void Medidas_fuera_de_rango_no_valen(int ancho, int alto)
    {
        var jpg = (byte[])Jpg.Clone();
        jpg[25] = (byte)(alto >> 8); jpg[26] = (byte)alto; jpg[27] = (byte)(ancho >> 8); jpg[28] = (byte)ancho;
        Assert.Null(FotoGaleria.Medidas(jpg, "jpg"));
    }

    [Fact]
    public void Lee_las_medidas_de_un_webp_y_rechaza_uno_incompleto()
    {
        // RIFF + WEBP + bloque VP8L de 1×1 (firma 0x2F y medidas 0 = 1 píxel)
        var cuerpo = new byte[] { 0x56, 0x50, 0x38, 0x4C, 0x0A, 0x00, 0x00, 0x00, 0x2F, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00 };
        var webp = "RIFF"u8.ToArray().Concat(BitConverter.GetBytes(4 + cuerpo.Length)).Concat("WEBP"u8.ToArray()).Concat(cuerpo).ToArray();
        Assert.Equal((1, 1), FotoGaleria.Medidas(webp, "webp"));

        var cortado = webp[..^4]; // RIFF dice más de lo que llegó
        Assert.Null(FotoGaleria.Medidas(cortado, "webp"));
    }

    [Fact]
    public async Task Quitar_la_foto_vuelve_a_la_generica()
    {
        await _svc.SubirFotoAsync(3, new MemoryStream(Jpg), Jpg.Length, Super);
        var r = await _svc.QuitarFotoAsync(3, Super);

        Assert.True(r.Success);
        Assert.Null(r.Data!.Logo);
        Assert.Null(_empresas.Empresas[3].Logo);
        Assert.Equal("GALERIA_FOTO_QUITADA", _auditoria.Filas[^1].Accion);
        Assert.Null(await _svc.AbrirFotoAsync(3, Super));
    }

    [Fact]
    public async Task Guarda_el_orden_y_las_listas_salen_en_ese_orden()
    {
        _empresas.Agregar(1);
        _empresas.Agregar(2);
        var r = await _svc.GuardarOrdenAsync(new GuardarOrdenGaleriasRequestDto { EmpresaIds = [2, 3, 1] }, Super);

        Assert.True(r.Success);
        Assert.Equal(new[] { 2, 3, 1 }, r.Data!.Select(e => e.EmpresaId));
        Assert.Equal(new[] { 2, 3, 1 }, (await _svc.ListarAsync(Super)).Data!.Select(e => e.EmpresaId));
        var fila = Assert.Single(_auditoria.Filas);
        Assert.Equal("GALERIAS_ORDEN_ACTUALIZADO", fila.Accion);
        Assert.Contains("1. Galeria Exportadores", fila.Detalle);
        Assert.Contains("2. Galeria Exportadores", fila.Detalle);
    }

    [Theory]
    [InlineData(new int[0])]
    [InlineData(new[] { 3, 1 })]          // falta una
    [InlineData(new[] { 3, 1, 2, 2 })]    // repite
    [InlineData(new[] { 3, 1, 2, 4 })]    // la 4 está inactiva
    [InlineData(new[] { 3, 1, 99 })]      // no existe
    public async Task El_orden_tiene_que_traer_cada_galeria_activa_una_vez(int[] ids)
    {
        _empresas.Agregar(1);
        _empresas.Agregar(2);
        var r = await _svc.GuardarOrdenAsync(new GuardarOrdenGaleriasRequestDto { EmpresaIds = [.. ids] }, Super);

        Assert.False(r.Success);
        Assert.Equal(0, _datos.Escrituras);
        Assert.Empty(_auditoria.Filas);
    }

    [Fact]
    public async Task El_mismo_orden_no_guarda_ni_anota_y_solo_el_SuperAdmin_lo_cambia()
    {
        _empresas.Agregar(1);
        var igual = await _svc.GuardarOrdenAsync(new GuardarOrdenGaleriasRequestDto { EmpresaIds = [3, 1] }, Super);
        var ajeno = await _svc.GuardarOrdenAsync(new GuardarOrdenGaleriasRequestDto { EmpresaIds = [1, 3] }, Admin);

        Assert.True(igual.Success);
        Assert.Equal(CodigosApiResponse.SinAlcance, ajeno.Codigo);
        Assert.Equal(0, _datos.Escrituras);
        Assert.Empty(_auditoria.Filas);
    }

    [Theory]
    [InlineData(null, null)]
    [InlineData("https://ejemplo.pe/foto.jpg", "https://ejemplo.pe/foto.jpg")]
    [InlineData("galerias/3/0123456789abcdef0123456789abcdef.webp", "/api/auth/galerias/3/foto?v=0123456789abcdef0123456789abcdef")]
    [InlineData("galerias/4/0123456789abcdef0123456789abcdef.webp", null)]
    [InlineData("galerias/3/../../appsettings.json", null)]
    [InlineData("C:\\fotos\\galeria.jpg", null)]
    public void La_pantalla_recibe_la_direccion_de_la_foto_y_nunca_una_ruta_ajena(string? logo, string? esperado)
        => Assert.Equal(esperado, FotoGaleria.UrlPublica(3, logo));

    private sealed class DatosEnMemoria(EmpresasEnMemoria empresas) : IGaleriaDatosRepository
    {
        public int Escrituras { get; private set; }

        public Task<bool> ActualizarContactoAsync(int empresaId, string direccion, string? telefono)
        {
            Escrituras++;
            if (!empresas.Empresas.TryGetValue(empresaId, out var e) || !e.Activo) return Task.FromResult(false);
            e.Direccion = direccion;
            e.Telefono = telefono;
            return Task.FromResult(true);
        }

        public Task<bool> ActualizarLogoAsync(int empresaId, string? logo)
        {
            Escrituras++;
            if (!empresas.Empresas.TryGetValue(empresaId, out var e) || !e.Activo) return Task.FromResult(false);
            e.Logo = logo;
            return Task.FromResult(true);
        }

        public Task<bool> GuardarOrdenAsync(IReadOnlyList<int> empresaIdsEnOrden)
        {
            Escrituras++;
            if (empresaIdsEnOrden.Any(id => !empresas.Empresas.TryGetValue(id, out var e) || !e.Activo)) return Task.FromResult(false);
            for (var i = 0; i < empresaIdsEnOrden.Count; i++) empresas.Empresas[empresaIdsEnOrden[i]].Orden = i + 1;
            return Task.FromResult(true);
        }
    }

    private sealed class Entorno(string raiz) : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = "Pruebas";
        public string ApplicationName { get; set; } = "GaleriaApi.Tests";
        public string ContentRootPath { get; set; } = raiz;
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }
}
