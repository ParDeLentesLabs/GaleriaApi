using DocumentFormat.OpenXml.Packaging;
using GaleriaApi.Api.BackgroundServices;
using GaleriaApi.Application.Services;
using GaleriaApi.Domain.Entities;
using GaleriaApi.Domain.Interfaces.Repositories;
using GaleriaApi.Domain.Services;
using Xunit;

namespace GaleriaApi.Tests;

/// <summary>
/// El contrato que sigue al vigente (a futuro) y la ampliación de plazo con adenda: cuándo nace FUTURO, que nunca
/// se cruce con el vigente, las fechas de la ampliación y la adenda impresa.
/// </summary>
public sealed class ContratoSiguienteTests
{
    private static readonly DateTime Hoy = new(2026, 10, 3);

    // ── estado con que nace el contrato siguiente ────────────────────────────────

    [Fact]
    public void EstadoAlCrear_SiEmpiezaDespuesDeHoy_QuedaFuturoYNoCierraAlVigente()
    {
        var (situacion, cierra) = ContratoSiguiente.EstadoAlCrear(Hoy.AddDays(1), Hoy);

        Assert.Equal(ContratoSiguiente.Futuro, situacion);
        Assert.False(cierra);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-10)]
    public void EstadoAlCrear_SiYaEmpezo_QuedaActualYCierraAlVigente(int dias)
    {
        var (situacion, cierra) = ContratoSiguiente.EstadoAlCrear(Hoy.AddDays(dias), Hoy);

        Assert.Equal(ContratoSiguiente.Actual, situacion);
        Assert.True(cierra);
    }

    [Fact]
    public void EstadoAlCrear_ComparaSoloLaFecha()
    {
        // Un inicio de hoy con hora no es "después de hoy".
        var (situacion, _) = ContratoSiguiente.EstadoAlCrear(Hoy.AddHours(23), Hoy.AddHours(1));
        Assert.Equal(ContratoSiguiente.Actual, situacion);
    }

    // ── no se cruza con el vigente ───────────────────────────────────────────────

    [Fact]
    public void MotivoSuperposicion_EmpezarElDiaQueTerminaElVigente_EstaBien()
    {
        Assert.Null(ContratoSiguiente.MotivoSuperposicion("00012", new DateTime(2026, 11, 15), new DateTime(2026, 11, 15)));
        Assert.Null(ContratoSiguiente.MotivoSuperposicion("00012", new DateTime(2026, 11, 15), new DateTime(2027, 1, 1)));
    }

    [Fact]
    public void MotivoSuperposicion_SinFinDelVigente_NoBloquea()
    {
        Assert.Null(ContratoSiguiente.MotivoSuperposicion("00012", null, Hoy));
    }

    [Fact]
    public void MotivoSuperposicion_EmpezarAntesDelFin_DiceHastaCuandoYQueUsar()
    {
        var motivo = ContratoSiguiente.MotivoSuperposicion("00012", new DateTime(2026, 11, 15), new DateTime(2026, 11, 14));

        Assert.NotNull(motivo);
        Assert.Contains("00012", motivo);
        Assert.Contains("15/11/2026", motivo);
        Assert.Contains("14/11/2026", motivo);
        Assert.Contains("Ampliar este contrato (adenda)", motivo);
    }

    // ── ampliación de plazo ──────────────────────────────────────────────────────

    [Fact]
    public void Ampliar_SumaLosMesesDesdeElFin()
    {
        var (finAnterior, finNuevo, total) = ContratoSiguiente.Ampliar(new DateTime(2026, 10, 15, 9, 30, 0), 1, 2);

        Assert.Equal(new DateTime(2026, 10, 15), finAnterior);
        Assert.Equal(new DateTime(2026, 12, 15), finNuevo);
        Assert.Equal(3, total);
    }

    [Fact]
    public void Ampliar_FinDeMes_QuedaEnElUltimoDiaDelMesNuevo()
    {
        var (_, finNuevo, _) = ContratoSiguiente.Ampliar(new DateTime(2026, 1, 31), 12, 1);
        Assert.Equal(new DateTime(2026, 2, 28), finNuevo);
    }

    [Fact]
    public void Ampliar_LasCuotasNuevasCubrenJustoLosMesesAgregados()
    {
        // Contrato del 15/10 por un mes (cuota de octubre) ampliado dos meses: noviembre y diciembre.
        var (finAnterior, finNuevo, _) = ContratoSiguiente.Ampliar(new DateTime(2026, 11, 15), 1, 2);
        var cuotas = CuotasDelContrato.Construir(finAnterior, 2, 300m);

        Assert.Equal([11, 12], cuotas.Select(c => c.Mes));
        Assert.Equal(finNuevo, cuotas[^1].Hasta);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(121)]
    public void Ampliar_FueraDeRango_Rechaza(int meses)
    {
        Assert.Throws<ArgumentException>(() => ContratoSiguiente.Ampliar(Hoy, 3, meses));
    }

    [Fact]
    public void Ampliar_SinFechaDeFin_Rechaza()
    {
        Assert.Throws<ArgumentException>(() => ContratoSiguiente.Ampliar(null, 3, 2));
    }

    [Fact]
    public void ContratoEnConflicto_EsUnaOperacionInvalida()
    {
        // Los catch existentes de InvalidOperationException lo siguen atrapando.
        Assert.IsAssignableFrom<InvalidOperationException>(new ContratoEnConflictoException("x"));
    }

    // ── fin «último día» y primer día libre (B-27) ───────────────────────────────

    [Fact]
    public void FinExclusivo_ConFinUltimoDia_EsElDiaSiguiente()
    {
        Assert.Equal(new DateTime(2027, 1, 1), ContratoSiguiente.FinExclusivo(new DateTime(2026, 1, 1), 12, new DateTime(2026, 12, 31)));
    }

    [Fact]
    public void FinExclusivo_ConFinMismoDia_EsElFin()
    {
        Assert.Equal(new DateTime(2027, 1, 15), ContratoSiguiente.FinExclusivo(new DateTime(2026, 1, 15), 12, new DateTime(2027, 1, 15)));
        // Un fin escrito más allá del plazo manda.
        Assert.Equal(new DateTime(2027, 6, 30), ContratoSiguiente.FinExclusivo(new DateTime(2026, 1, 1), 12, new DateTime(2027, 6, 30)));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(5000)]
    public void FinExclusivo_SinPlazoCreible_EsElFin(int meses)
    {
        Assert.Equal(new DateTime(2026, 12, 31), ContratoSiguiente.FinExclusivo(new DateTime(2026, 1, 1), meses, new DateTime(2026, 12, 31)));
    }

    [Fact]
    public void FinExclusivo_SinInicioOSinFin()
    {
        Assert.Equal(new DateTime(2026, 12, 31), ContratoSiguiente.FinExclusivo(null, 12, new DateTime(2026, 12, 31, 18, 0, 0)));
        Assert.Equal(new DateTime(2026, 3, 1), ContratoSiguiente.FinExclusivo(new DateTime(2026, 1, 1), 2, null));
        Assert.Null(ContratoSiguiente.FinExclusivo(null, 12, null));
    }

    [Fact]
    public void MotivoSuperposicion_ConFinUltimoDia_ElSiguienteEmpiezaAlDiaSiguiente()
    {
        var fin = new DateTime(2026, 12, 31);
        var libre = new DateTime(2027, 1, 1);

        var motivo = ContratoSiguiente.MotivoSuperposicion("00012", fin, libre, fin);
        Assert.NotNull(motivo);
        Assert.Contains("31/12/2026", motivo);
        Assert.Contains("01/01/2027", motivo);

        Assert.Null(ContratoSiguiente.MotivoSuperposicion("00012", fin, libre, libre));
        Assert.Null(ContratoSiguiente.MotivoSuperposicion("00012", null, null, fin));
    }

    [Fact]
    public void Ampliar_ConFinUltimoDia_NoRepiteNiPierdeMeses()
    {
        // 01/01–31/12/2026 (12 cuotas) ampliado 6 meses: cuotas de enero a junio de 2027 y fin el 30/06/2027.
        var plazo = ContratoSiguiente.Ampliar(new DateTime(2026, 1, 1), new DateTime(2026, 12, 31), 12, 6);

        Assert.Equal(new DateTime(2026, 12, 31), plazo.FinAnterior);
        Assert.Equal(new DateTime(2027, 6, 30), plazo.FinNuevo);
        Assert.Equal(18, plazo.MesesTotal);
        Assert.Equal(new DateTime(2027, 1, 1), plazo.InicioCuotas);

        var originales = CuotasDelContrato.Construir(new DateTime(2026, 1, 1), 12, 300m).Select(c => (c.Anno, c.Mes));
        var nuevas = CuotasDelContrato.Construir(plazo.InicioCuotas, 6, 300m).Select(c => (c.Anno, c.Mes)).ToList();
        Assert.Equal(new[] { (2027, 1), (2027, 2), (2027, 3), (2027, 4), (2027, 5), (2027, 6) }, nuevas);
        Assert.Empty(originales.Intersect(nuevas));
    }

    [Fact]
    public void Ampliar_DosVecesConFinUltimoDia_TerminaElUltimoDiaDelMes()
    {
        var segunda = ContratoSiguiente.Ampliar(new DateTime(2026, 1, 1), new DateTime(2027, 6, 30), 18, 6);

        Assert.Equal(new DateTime(2027, 7, 1), segunda.InicioCuotas);
        Assert.Equal(new DateTime(2027, 12, 31), segunda.FinNuevo);
    }

    [Fact]
    public void Ampliar_ConFinMismoDia_SigueIgual()
    {
        var plazo = ContratoSiguiente.Ampliar(new DateTime(2026, 1, 15), new DateTime(2027, 1, 15), 12, 6);

        Assert.Equal(new DateTime(2027, 1, 15), plazo.InicioCuotas);
        Assert.Equal(new DateTime(2027, 7, 15), plazo.FinNuevo);
    }

    [Fact]
    public void Ampliar_SinFinPeroConInicioYPlazo_UsaElPlazo()
    {
        var plazo = ContratoSiguiente.Ampliar(new DateTime(2026, 3, 1), null, 2, 1);

        Assert.Equal(new DateTime(2026, 5, 1), plazo.InicioCuotas);
        Assert.Equal(new DateTime(2026, 6, 1), plazo.FinNuevo);
    }

    // ── activación automática ────────────────────────────────────────────────────

    [Fact]
    public void ActivacionAutomatica_CorreCadaHora()
    {
        Assert.Equal(TimeSpan.FromHours(1), ContratosFuturosHostedService.HastaLaProximaVuelta(new DateTime(2026, 10, 3, 10, 0, 0)));
    }

    [Fact]
    public void ActivacionAutomatica_CercaDeLaMedianoche_EsperaSoloHastaElDiaSiguiente()
    {
        var espera = ContratosFuturosHostedService.HastaLaProximaVuelta(new DateTime(2026, 10, 3, 23, 30, 0));
        Assert.Equal(TimeSpan.FromMinutes(31), espera);
    }

    // ── adenda impresa ───────────────────────────────────────────────────────────

    private static ContratoData Datos() => new(
        PadronId: 7,
        Puesto: "00012",
        Nombre: "INQUILINO DE PRUEBA",
        Dni: "40000001",
        Ruc: null,
        Direccion: "Av. de Prueba 100",
        Metraje: 12.5m,
        PagoMensual: 300m,
        NumeroMeses: 3m,
        FechaInicio: new DateTime(2026, 8, 15),
        FechaFin: new DateTime(2027, 1, 15),
        Moneda: "SOLES",
        Upe: "12",
        PisoNombre: "PRIMER PISO",
        ArrendadorNombre: "ARRENDADOR DE PRUEBA SAC",
        ArrendadorRuc: "20000000001",
        ArrendadorDireccion: "Jr. de Prueba 200");

    private static AmpliacionContrato Adenda(decimal pago = 350m, string? moneda = "SOLES") => new(
        AmpliacionId: 41,
        PadronId: 7,
        Reg: 905,
        Tienda: "00012",
        Numero: 2,
        FechaFinAnterior: new DateTime(2026, 11, 15),
        FechaFinNueva: new DateTime(2027, 1, 15),
        MesesAnteriores: 3,
        MesesAgregados: 2,
        PagoMensual: pago,
        Moneda: moneda,
        Observacion: null,
        Usuario: "qa",
        // 03:00 UTC del 3 de octubre todavía es 2 de octubre en Lima.
        FechaRegistroUtc: new DateTime(2026, 10, 3, 3, 0, 0));

    [Fact]
    public void Adenda_ResuelveSusMarcadores()
    {
        var texto = ContratoHelper.Resolver(
            "N° {{ADENDA_NUMERO}}: del {{ADENDA_FIN_ANTERIOR}} al {{ADENDA_FIN_NUEVO}}, {{ADENDA_MESES_NUM}} ({{ADENDA_MESES_TEXTO}}) " +
            "meses, total {{ADENDA_PLAZO_TOTAL_NUM}} ({{ADENDA_PLAZO_TOTAL_TEXTO}}), firmada el {{ADENDA_FECHA}}.",
            Datos(), Adenda());

        Assert.Equal(
            "N° 2: del 15 de Noviembre del 2026 al 15 de Enero del 2027, 02 (DOS) meses, total 05 (CINCO), " +
            "firmada el 02 de Octubre del 2026.",
            texto);
    }

    [Fact]
    public void Adenda_SinAmpliacion_DejaLosMarcadoresDeAdenda()
    {
        // En el contrato normal no hay adenda: sus marcadores no se tocan.
        Assert.Equal("{{ADENDA_NUMERO}}", ContratoHelper.Resolver("{{ADENDA_NUMERO}}", Datos()));
    }

    [Fact]
    public void Adenda_LasClausulasNoDejanMarcadoresSinResolver()
    {
        var datos = ContratoHelper.DatosDeLaAdenda(Datos(), Adenda());
        foreach (var c in PlantillaDefault.ClausulasAdenda())
        {
            Assert.DoesNotContain("{{", ContratoHelper.Resolver(c.Cuerpo, datos, Adenda()));
        }
    }

    [Fact]
    public void Adenda_UsaElPagoYLaMonedaAcordadosParaLosMesesNuevos()
    {
        var datos = ContratoHelper.DatosDeLaAdenda(Datos(), Adenda(pago: 420m, moneda: "DOLARES"));
        Assert.Equal(420m, datos.PagoMensual);
        Assert.Equal("DOLARES", datos.Moneda);

        var sinMoneda = ContratoHelper.DatosDeLaAdenda(Datos(), Adenda(moneda: null));
        Assert.Equal("SOLES", sinMoneda.Moneda);
    }

    [Fact]
    public void Adenda_EncabezadoConNumeroTiendaYPartes()
    {
        var encabezado = ContratoHelper.EncabezadoAdenda(Datos(), Adenda());
        var intro = string.Concat(encabezado.Introduccion.Select(p => p.Texto));

        Assert.Equal("ADENDA Nº 2 AL CONTRATO DE ARRENDAMIENTO", encabezado.Titulo);
        Assert.Contains("Adenda Nº 2 de ampliación de plazo", intro);
        Assert.Contains("Tienda 00012 (Reg 905)", intro);
        Assert.Contains("ARRENDADOR DE PRUEBA SAC con RUC. Nº 20000000001,", intro);
        Assert.Contains("INQUILINO DE PRUEBA con DNI Nº 40000001,", intro);
        Assert.Contains(encabezado.Introduccion, p => p.Texto == "EL ARRENDADOR" && p.Negrita);
    }

    [Fact]
    public void SinDocumentoNiDomicilio_QuedaLaLineaParaLlenar()
    {
        var sinDatos = Datos() with { Dni = null, Ruc = " ", Direccion = "" };
        var intro = string.Concat(ContratoHelper.EncabezadoAdenda(sinDatos, Adenda()).Introduccion.Select(p => p.Texto));

        Assert.Contains($"con DNI Nº {ContratoHelper.LineaParaLlenar},", intro);
        Assert.Contains($"con domicilio en {ContratoHelper.LineaParaLlenar},", intro);
        Assert.DoesNotContain("Nº ,", intro);
    }

    [Fact]
    public void Contrato_ConservaSuEncabezado()
    {
        var encabezado = ContratoHelper.EncabezadoContrato(Datos());
        Assert.Equal("CONTRATO DE ARRENDAMIENTO", encabezado.Titulo);
        Assert.StartsWith("Conste por el presente documento privado, el Contrato de Arrendamiento",
            encabezado.Introduccion[0].Texto);
    }

    [Fact]
    public void Adenda_Word_TieneTituloPlazoYMonto()
    {
        var bytes = WordGenerator.GenerarAdenda(Datos(), Adenda());

        using var ms = new MemoryStream(bytes);
        using var doc = WordprocessingDocument.Open(ms, false);
        var texto = doc.MainDocumentPart!.Document.Body!.InnerText;

        Assert.Contains("ADENDA Nº 2 AL CONTRATO DE ARRENDAMIENTO", texto);
        Assert.Contains("02 (DOS) MESES", texto);
        Assert.Contains("15 de Enero del 2027", texto);
        Assert.Contains("S/ 350", texto);
        Assert.Contains("EL ARRENDATARIO", texto);
        Assert.DoesNotContain("{{", texto);
    }

    [Fact]
    public void Adenda_Pdf_SeGenera()
    {
        var pdf = PdfGenerator.GenerarAdenda(Datos(), Adenda());
        Assert.True(pdf.Length > 1000);
        Assert.Equal("%PDF", System.Text.Encoding.ASCII.GetString(pdf, 0, 4));
    }

    // ── fechas y plazo del contrato que se guarda (B-07, B-37 del 3.er QA) ─────────

    [Theory]
    [InlineData("2026-01-01", "2026-12-31", 12)]   // fin «último día»
    [InlineData("2026-01-15", "2027-01-15", 12)]   // fin el mismo día del mes
    [InlineData("2026-01-31", "2026-02-28", 1)]    // mes corto
    [InlineData("2026-10-01", "2027-03-31", 6)]
    public void FechasYPlazo_QueCalzan_SeAceptan(string inicio, string fin, int meses)
        => Assert.Null(ContratoSiguiente.MotivoFechasInvalidas(DateTime.Parse(inicio), DateTime.Parse(fin), meses));

    [Fact]
    public void UnPlazoMasLargoQueLasFechas_SeRechaza()
    {
        // B-37: el plazo pasó de 18 a 24 meses sin tocar las fechas.
        var motivo = ContratoSiguiente.MotivoFechasInvalidas(new DateTime(2026, 1, 1), new DateTime(2027, 6, 30), 24);

        Assert.NotNull(motivo);
        Assert.Contains("24 mes(es)", motivo);
        Assert.Contains("unos 18 mes(es)", motivo);
    }

    [Theory]
    [InlineData(24.5)]   // B-42: con decimales se saltaba la regla
    [InlineData(-1)]
    [InlineData(1201)]
    public void UnPlazoConDecimalesOFueraDeRango_SeRechaza(double meses)
        => Assert.NotNull(ContratoSiguiente.MotivoFechasInvalidas(new DateTime(2026, 1, 1), new DateTime(2026, 12, 31), (decimal)meses));

    [Fact]
    public void UnPlazoConUnMesDeMas_SeRechaza()
        // B-43: con la holgura de 31 días pasaba (fechas de 13 meses para un plazo de 12).
        => Assert.NotNull(ContratoSiguiente.MotivoFechasInvalidas(new DateTime(2026, 1, 1), new DateTime(2027, 1, 31), 12));

    [Fact]
    public void SinPlazo_CeroOVacio_Vale()
    {
        Assert.Null(ContratoSiguiente.MotivoFechasInvalidas(new DateTime(2026, 1, 1), new DateTime(2026, 12, 31), 0));
        Assert.Null(ContratoSiguiente.MotivoFechasInvalidas(new DateTime(2026, 1, 1), new DateTime(2026, 12, 31), null));
    }

    [Fact]
    public void UnPlazoMasCortoQueLasFechas_TambienSeRechaza()
        => Assert.NotNull(ContratoSiguiente.MotivoFechasInvalidas(new DateTime(2026, 1, 1), new DateTime(2027, 12, 31), 12));

    [Theory]
    [InlineData("0001-01-01", null)]
    [InlineData("9999-12-01", null)]
    [InlineData("2026-01-01", "9999-12-31")]
    [InlineData("1899-12-31", "2026-01-01")]
    public void FechasFueraDe1900A2100_SeRechazan(string inicio, string? fin)
        => Assert.NotNull(ContratoSiguiente.MotivoFechasInvalidas(DateTime.Parse(inicio), fin is null ? null : DateTime.Parse(fin), null));

    [Fact]
    public void UnFinAntesDelInicio_SeRechaza()
        => Assert.Contains("anterior", ContratoSiguiente.MotivoFechasInvalidas(new DateTime(2026, 5, 1), new DateTime(2026, 4, 30), null));

    [Fact]
    public void SinLasDosFechasOSinPlazo_NoSeExigeQueCalcen()
    {
        Assert.Null(ContratoSiguiente.MotivoFechasInvalidas(null, null, 12));
        Assert.Null(ContratoSiguiente.MotivoFechasInvalidas(new DateTime(2026, 1, 1), null, 12));
        Assert.Null(ContratoSiguiente.MotivoFechasInvalidas(new DateTime(2026, 1, 1), new DateTime(2030, 1, 1), null));
        Assert.Null(ContratoSiguiente.MotivoFechasInvalidas(new DateTime(2026, 1, 1), new DateTime(2030, 1, 1), 0));
    }

    [Fact]
    public void FinExclusivo_ConUnInicioCercaDel9999_NoDesborda()
    {
        // B-07: AddMonths pasaba del año 9999 y la consulta de la tienda respondía 500.
        Assert.Equal(new DateTime(9999, 12, 31), ContratoSiguiente.FinExclusivo(new DateTime(9999, 6, 1), 12, new DateTime(9999, 12, 31)));
        Assert.Null(ContratoSiguiente.FinExclusivo(new DateTime(9999, 6, 1), 12, null));
    }

    [Theory]
    [InlineData("9000-01-01")]
    [InlineData("9999-12-31")]
    public void Ampliar_UnContratoConUnFinFueraDeRango_PideCorregirlo(string fin)
        => Assert.Throws<ArgumentException>(() => ContratoSiguiente.Ampliar(null, DateTime.Parse(fin), 12, 6));

    [Fact]
    public void Contrato_Word_ConUnCaracterDeControlEnElNombre_SeGeneraIgual()
    {
        // F-15: un carácter de control pegado en el nombre hacía fallar a System.Xml al guardar el Word.
        var datos = Datos() with { Nombre = "INQUILINO DE PRUEBA" };

        var bytes = WordGenerator.Generar(datos, PlantillaDefault.Clausulas());

        using var ms = new MemoryStream(bytes);
        using var doc = WordprocessingDocument.Open(ms, false);
        Assert.Contains("INQUILINO DE PRUEBA", doc.MainDocumentPart!.Document.Body!.InnerText);
    }
}
