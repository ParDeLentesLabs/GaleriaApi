using GaleriaApi.Domain.Entities;
using GaleriaApi.Domain.Services;
using Xunit;

namespace GaleriaApi.Tests;

/// <summary>
/// Historial de un cliente o de una tienda: quién es la misma persona, cómo se busca, el estado de cada contrato y las
/// sumas de la ficha. Todo sobre datos en memoria: las consultas a la base se prueban sobre la copia de pruebas.
/// </summary>
public class HistorialTests
{
    private static NodoPersona Ficha(int id, string nombre, string? dni = null, string? ruc = null, string? ce = null, string? representante = null) =>
        new(EsFicha: true, Id: id, InquilinoId: id, Nombre: nombre, Dni: dni, Ruc: ruc, Ce: ce, Representante: representante,
            Inicio: null, Fin: null, Puesto: null, Estado: null);

    private static NodoPersona Contrato(
        int id, string nombre, string? dni = null, string? ruc = null, int? ficha = null, string puesto = "A-1",
        string estado = "ACTUAL", DateTime? inicio = null, DateTime? fin = null) =>
        new(EsFicha: false, Id: id, InquilinoId: ficha, Nombre: nombre, Dni: dni, Ruc: ruc, Ce: null, Representante: null,
            Inicio: inicio, Fin: fin, Puesto: puesto, Estado: estado);

    private static HistorialContrato Fila(int padronId, int? reg, string tienda = "A-1", string estado = "ACTUAL") =>
        new() { PadronId = padronId, Reg = reg, Tienda = tienda, Estado = estado };

    private static HistorialRecibo Recibo(
        string tienda, int? reg, decimal soles = 0m, decimal dolares = 0m, bool anulado = false, int anno = 2026) =>
        new(1, new DateTime(anno, 3, 5), "0001", tienda, reg, "ALQUILER", "ALQUILER MARZO", soles + dolares,
            dolares > 0 ? Monedas.Dolares : Monedas.Soles, soles, dolares, anulado, null, null, null, null);

    private static HistorialCuota Cuota(
        string tienda, int? reg, decimal importe, decimal pagado = 0m, decimal descontado = 0m, string moneda = Monedas.Soles,
        bool cancelada = false, bool vencida = false) =>
        new(1, tienda, reg, "ALQUILER", "ALQUILER", 3, 2026, new DateTime(2026, 3, 1), importe, pagado, descontado, moneda,
            cancelada, cancelada ? "0001" : null, vencida);

    // ── La clave ────────────────────────────────────────────────────────────────────────────────

    [Theory]
    [InlineData("D:45678901", TipoClavePersona.Dni, "45678901")]
    [InlineData(" d:45678901 ", TipoClavePersona.Dni, "45678901")]
    [InlineData("R:20601998877", TipoClavePersona.Ruc, "20601998877")]
    [InlineData("I:7031", TipoClavePersona.Inquilino, "7031")]
    [InlineData("N:Juan  Pérez", TipoClavePersona.Nombre, "JUAN PEREZ")]
    public void Parsear_ReconoceLasCuatroClaves(string clave, TipoClavePersona tipo, string valor)
    {
        var parseada = ClaveHistorial.Parsear(clave);

        Assert.NotNull(parseada);
        Assert.Equal(tipo, parseada!.Tipo);
        Assert.Equal(valor, parseada.Valor);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("D:")]
    [InlineData("D")]
    [InlineData("X:123")]
    [InlineData("I:0")]
    [InlineData("I:abc")]
    [InlineData("I:-4")]
    [InlineData("N:   ")]
    public void Parsear_RechazaLoQueNoTieneElFormato(string? clave)
    {
        Assert.Null(ClaveHistorial.Parsear(clave));
    }

    [Fact]
    public void Parsear_RechazaUnaClaveDeMasDeDoscientosCaracteres()
    {
        Assert.Null(ClaveHistorial.Parsear("N:" + new string('A', 201)));
    }

    [Fact]
    public void LaMarcaDeLaClaveEsLaMismaQueLaDeSusFilas()
    {
        Assert.Equal("D:45678901", ClaveHistorial.Parsear("d:45678901")!.Token);
        Assert.Equal("I:7031", ClaveHistorial.Parsear("I:7031")!.Token);
        Assert.Equal("N:JUAN PEREZ", ClaveHistorial.Parsear("N: juan pérez")!.Token);
    }

    [Theory]
    [InlineData(null, null)]
    [InlineData("", null)]
    [InlineData("0", null)]
    [InlineData("-", null)]
    [InlineData("S/N", null)]
    [InlineData("0000", null)]
    [InlineData("00000000", null)]
    [InlineData("11111111", null)]
    [InlineData("-----", null)]
    [InlineData("12345678", "12345678")]
    [InlineData("  12345678 ", "12345678")]
    [InlineData("e123456", "E123456")]
    public void DocumentoUtil_DescartaLosValoresDeRelleno(string? valor, string? esperado)
    {
        Assert.Equal(esperado, ClaveHistorial.DocumentoUtil(valor));
    }

    // ── Quién es quién ──────────────────────────────────────────────────────────────────────────

    [Fact]
    public void LaFichaYSusContratosSonLaMismaPersona()
    {
        var agrupacion = HistorialPersonas.Agrupar(
        [
            Ficha(7, "Juan Pérez"),
            Contrato(100, "Juan Pérez", ficha: 7, puesto: "A-1"),
            Contrato(101, "J. Perez", ficha: 7, puesto: "B-2"),
        ]);

        var grupo = Assert.Single(agrupacion.Grupos);
        Assert.Equal(3, grupo.Nodos.Count);
        Assert.Equal("I:7", grupo.Clave);
        Assert.Equal(7, grupo.InquilinoId);
    }

    [Fact]
    public void LosContratosConElMismoDniSinFichaSonLaMismaPersona()
    {
        var agrupacion = HistorialPersonas.Agrupar(
        [
            Contrato(100, "Juan Pérez", dni: "45678901"),
            Contrato(101, "Juan Perez Soto", dni: "45678901", puesto: "B-2"),
        ]);

        var grupo = Assert.Single(agrupacion.Grupos);
        Assert.Equal("D:45678901", grupo.Clave);
        Assert.Equal(2, grupo.Contratos.Count());
    }

    [Fact]
    public void DosPersonasConElMismoNombreYDistintoDniSonDosPersonas()
    {
        var agrupacion = HistorialPersonas.Agrupar(
        [
            Contrato(100, "Juan Pérez", dni: "45678901"),
            Contrato(101, "Juan Pérez", dni: "10203040", puesto: "B-2"),
        ]);

        Assert.Equal(2, agrupacion.Grupos.Count);
    }

    [Fact]
    public void ElRucUneLosContratosAunqueUnoNoTengaDni_YLaClavePrefiereElDocumento()
    {
        var agrupacion = HistorialPersonas.Agrupar(
        [
            Contrato(100, "Comercial Sur SAC", dni: "45678901", ruc: "20601998877"),
            Contrato(101, "Comercial Sur SAC", ruc: "20601998877", puesto: "B-2"),
        ]);

        var grupo = Assert.Single(agrupacion.Grupos);
        Assert.Equal("D:45678901", grupo.Clave);
        Assert.Equal("20601998877", grupo.Ruc);
        Assert.Same(grupo, agrupacion.Encontrar(ClaveHistorial.Parsear("R:20601998877")!));
        Assert.Same(grupo, agrupacion.Encontrar(ClaveHistorial.Parsear("D:45678901")!));
    }

    [Fact]
    public void ElDocumentoDeRellenoNoJuntaAGenteDistinta()
    {
        var agrupacion = HistorialPersonas.Agrupar(
        [
            Contrato(100, "Ana Ríos", dni: "00000000"),
            Contrato(101, "Luis Soto", dni: "00000000", puesto: "B-2"),
        ]);

        Assert.Equal(2, agrupacion.Grupos.Count);
        Assert.All(agrupacion.Grupos, g => Assert.StartsWith("N:", g.Clave));
    }

    [Fact]
    public void SinDocumentoNiFicha_ElNombreUneAunqueCambienLasTildesYLosEspacios()
    {
        var agrupacion = HistorialPersonas.Agrupar(
        [
            Contrato(100, "Ana  Ríos"),
            Contrato(101, "ANA RIOS", puesto: "B-2"),
            Contrato(102, "Ana Ríos Díaz", puesto: "C-3"),
        ]);

        Assert.Equal(2, agrupacion.Grupos.Count);
        var ana = agrupacion.Encontrar(ClaveHistorial.Parsear("N:ana rios")!);
        Assert.NotNull(ana);
        Assert.Equal(2, ana!.Contratos.Count());
    }

    [Fact]
    public void ElCarneDeExtranjeriaDeLaFichaUneElContratoQueLoGuardoComoDni()
    {
        var agrupacion = HistorialPersonas.Agrupar(
        [
            Ficha(9, "Wei Chen", ce: "001234567"),
            Contrato(100, "Wei Chen", dni: "001234567"),
        ]);

        var grupo = Assert.Single(agrupacion.Grupos);
        Assert.Equal(2, grupo.Nodos.Count);
        Assert.Equal("D:001234567", grupo.Clave);
    }

    [Fact]
    public void LasFichasRepetidasConElMismoDniSeJuntan_YManda_LaMasAntigua()
    {
        var agrupacion = HistorialPersonas.Agrupar(
        [
            Ficha(20, "Rosa Medina", dni: "45678901"),
            Ficha(12, "Rosa Medina Paz", dni: "45678901"),
        ]);

        var grupo = Assert.Single(agrupacion.Grupos);
        Assert.Equal("Rosa Medina Paz", grupo.Nombre);
        Assert.Equal(12, grupo.InquilinoId);
    }

    [Fact]
    public void SinFicha_MandaElContratoMasReciente()
    {
        var agrupacion = HistorialPersonas.Agrupar(
        [
            Contrato(100, "Pedro Gil", dni: "45678901", inicio: new DateTime(2024, 1, 1)),
            Contrato(101, "Pedro Gil Ramos", dni: "45678901", inicio: new DateTime(2026, 1, 1), puesto: "B-2"),
        ]);

        Assert.Equal("Pedro Gil Ramos", Assert.Single(agrupacion.Grupos).Nombre);
    }

    [Fact]
    public void UnaFilaSinNombreNiDatosNoEsNadie()
    {
        var agrupacion = HistorialPersonas.Agrupar([Contrato(100, "  ")]);

        Assert.Empty(agrupacion.Grupos);
    }

    [Fact]
    public void LaClaveDeUnGrupoSiempreLoEncuentraDeNuevo()
    {
        var agrupacion = HistorialPersonas.Agrupar(
        [
            Ficha(1, "Con ficha"),
            Ficha(2, "Con dni", dni: "45678901"),
            Ficha(3, "Con ruc", ruc: "20601998877"),
            Contrato(100, "Solo nombre ñandú"),
            Contrato(101, "Relleno", dni: "00000"),
        ]);

        Assert.Equal(5, agrupacion.Grupos.Count);
        foreach (var grupo in agrupacion.Grupos)
        {
            var clave = ClaveHistorial.Parsear(grupo.Clave);
            Assert.NotNull(clave);
            Assert.Same(grupo, agrupacion.Encontrar(clave!));
        }
    }

    [Fact]
    public void ClaveDeContrato_DaLaClaveDeSuPersona()
    {
        var agrupacion = HistorialPersonas.Agrupar([Ficha(7, "Juan Pérez", dni: "45678901"), Contrato(100, "Juan", ficha: 7)]);

        Assert.Equal("D:45678901", agrupacion.ClaveDeContrato(100));
        Assert.Null(agrupacion.ClaveDeContrato(999));
    }

    // ── Búsqueda ────────────────────────────────────────────────────────────────────────────────

    private static AgrupacionPersonas Gente() => HistorialPersonas.Agrupar(
    [
        Ficha(1, "Juan Pérez", dni: "45678901"),
        Ficha(2, "María Pérez Soto", dni: "10203040", representante: "Carlos Quispe"),
        Ficha(3, "Pérez e Hijos SAC", ruc: "20601998877"),
        Ficha(4, "Ana Ríos", dni: "45670000"),
        Contrato(100, "Luis Soto", dni: "70010203", puesto: "A-1"),
    ]);

    [Fact]
    public void Buscar_ExcluyeMayusculasYTildes_YPoneAntesLosNombresQueEmpiezanIgual()
    {
        var encontradas = HistorialPersonas.Buscar(Gente(), "perez", 10);

        Assert.Equal(3, encontradas.Count);
        Assert.Equal("Pérez e Hijos SAC", encontradas[0].Nombre);
        Assert.Contains(encontradas, g => g.Nombre == "Juan Pérez");
    }

    [Fact]
    public void Buscar_UnaFraseConVariasPalabrasExigeTodasSinImportarElOrden()
    {
        var encontradas = HistorialPersonas.Buscar(Gente(), "soto perez", 10);

        Assert.Equal("María Pérez Soto", Assert.Single(encontradas).Nombre);
    }

    [Fact]
    public void Buscar_ElDocumentoExactoVaPrimero_YElParcialTambienSirve()
    {
        Assert.Equal("Juan Pérez", Assert.Single(HistorialPersonas.Buscar(Gente(), "45678901", 10)).Nombre);

        var parcial = HistorialPersonas.Buscar(Gente(), "4567", 10);
        Assert.Equal(2, parcial.Count);
    }

    [Fact]
    public void Buscar_TambienPorRucYPorElRepresentante()
    {
        Assert.Equal("Pérez e Hijos SAC", Assert.Single(HistorialPersonas.Buscar(Gente(), "20601998877", 10)).Nombre);
        Assert.Equal("María Pérez Soto", Assert.Single(HistorialPersonas.Buscar(Gente(), "quispe", 10)).Nombre);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("a")]
    [InlineData("   ")]
    public void Buscar_ConMenosDeDosLetrasNoTraeNada(string? texto)
    {
        Assert.Empty(HistorialPersonas.Buscar(Gente(), texto, 10));
    }

    [Fact]
    public void Buscar_RespetaElMaximo_YLoQueNoCoincideNoSale()
    {
        Assert.Single(HistorialPersonas.Buscar(Gente(), "perez", 1));
        Assert.Empty(HistorialPersonas.Buscar(Gente(), "zzzz", 10));
        Assert.Empty(HistorialPersonas.Buscar(Gente(), "perez", 0));
    }

    [Fact]
    public void ElResumenDeLaBusqueda_CuentaContratosVigentesYTiendas()
    {
        var agrupacion = HistorialPersonas.Agrupar(
        [
            Contrato(100, "Ana Ríos", dni: "45678901", puesto: "B-2", estado: "ACTUAL"),
            Contrato(101, "Ana Ríos", dni: "45678901", puesto: "A-1", estado: "VENCIDO"),
            Contrato(102, "Ana Ríos", dni: "45678901", puesto: "A-1", estado: "FUTURO"),
            Contrato(103, "Ana Ríos", dni: "45678901", puesto: "C-9", estado: "ANULADO"),
        ]);

        var resumen = HistorialPersonas.Resumen(Assert.Single(agrupacion.Grupos));

        Assert.Equal("D:45678901", resumen.Clave);
        Assert.Equal("45678901", resumen.Documento);
        Assert.Equal(4, resumen.Contratos);
        Assert.Equal(2, resumen.Vigentes);
        Assert.Equal("A-1, B-2, C-9", resumen.Tiendas);
    }

    [Fact]
    public void ElResumenDeLaBusqueda_RecortaLaListaDeTiendas()
    {
        var contratos = Enumerable.Range(1, 9).Select(i => Contrato(100 + i, "Ana Ríos", dni: "45678901", puesto: $"T-{i}")).ToList();

        var resumen = HistorialPersonas.Resumen(Assert.Single(HistorialPersonas.Agrupar(contratos).Grupos));

        Assert.Equal("T-1, T-2, T-3, T-4, T-5, T-6 y 3 más", resumen.Tiendas);
    }

    [Fact]
    public void UnaFichaSinContratosSeBuscaIgual()
    {
        var resumen = HistorialPersonas.Resumen(Assert.Single(HistorialPersonas.Buscar(Gente(), "ana rios", 5)));

        Assert.Equal(0, resumen.Contratos);
        Assert.Equal(string.Empty, resumen.Tiendas);
    }

    // ── Estado del contrato ─────────────────────────────────────────────────────────────────────

    [Theory]
    [InlineData("ACTUAL", "ACTIVO", false, "S", "ACTUAL")]
    [InlineData("actual", "activo", false, null, "ACTUAL")]
    [InlineData("", "ACTIVO", false, "", "ACTUAL")]
    [InlineData("FUTURO", "ACTIVO", false, "S", "FUTURO")]
    [InlineData("ACTUAL", "VENCIDO", false, "S", "VENCIDO")]
    [InlineData("VENCIDO", "VENCIDO", false, "S", "VENCIDO")]
    [InlineData("ACTUAL", "ACTIVO", false, "N", "INACTIVO")]
    [InlineData("ACTUAL", "ACTIVO", true, "S", "DADO DE BAJA")]
    [InlineData("FUTURO", "ACTIVO", true, "S", "DADO DE BAJA")]
    [InlineData("ANULADO", "ANULADO", true, "S", "ANULADO")]
    [InlineData("ACTUAL", "ANULADO", false, "S", "ANULADO")]
    [InlineData("ANTERIOR", "", false, "", "ANTERIOR")]
    [InlineData("", "", false, "", "SIN ESTADO")]
    public void EstadoDe_LoQueSeLeDiceAlContrato(string situacion, string estadoContrato, bool borrado, string? activo, string esperado)
    {
        Assert.Equal(esperado, HistorialPersonas.EstadoDe(situacion, estadoContrato, borrado, activo));
    }

    [Fact]
    public void SituacionDeTienda_ManditaElActual_LuegoElFuturo_LuegoElVencido()
    {
        var vencido = Contrato(1, "Uno", estado: "VENCIDO");
        var futuro = Contrato(2, "Dos", estado: "FUTURO");
        var actual = Contrato(3, "Tres", estado: "ACTUAL");
        var anulado = Contrato(4, "Cuatro", estado: "ANULADO");

        Assert.Equal(("ACTUAL", actual), HistorialPersonas.SituacionDeTienda([vencido, futuro, actual, anulado]));
        Assert.Equal(("FUTURO", futuro), HistorialPersonas.SituacionDeTienda([vencido, futuro, anulado]));
        Assert.Equal(("VENCIDO", vencido), HistorialPersonas.SituacionDeTienda([vencido, anulado]));
        Assert.Equal(("LIBRE", null), HistorialPersonas.SituacionDeTienda([anulado]));
        Assert.Equal(("LIBRE", null), HistorialPersonas.SituacionDeTienda([]));
    }

    [Fact]
    public void SituacionDeTienda_ConDosActuales_GanaElQueTerminaMasTarde()
    {
        var viejo = Contrato(1, "Viejo", inicio: new DateTime(2024, 1, 1), fin: new DateTime(2025, 1, 1));
        var nuevo = Contrato(2, "Nuevo", inicio: new DateTime(2026, 1, 1), fin: new DateTime(2027, 1, 1));

        Assert.Equal(nuevo, HistorialPersonas.SituacionDeTienda([viejo, nuevo]).Ocupante);
        Assert.Equal(nuevo, HistorialPersonas.SituacionDeTienda([nuevo, viejo]).Ocupante);
    }

    [Fact]
    public void SituacionDeTienda_ConElMismoFin_GanaElDeMayorNumero()
    {
        var uno = Contrato(1, "Uno", fin: new DateTime(2027, 1, 1));
        var dos = Contrato(2, "Dos", fin: new DateTime(2027, 1, 1));

        Assert.Equal(dos, HistorialPersonas.SituacionDeTienda([uno, dos]).Ocupante);
    }

    // ── Cuotas ──────────────────────────────────────────────────────────────────────────────────

    [Fact]
    public void LaCuotaCancelada_NoDebeNada()
    {
        var cuota = Cuota("A-1", 1, 500m, pagado: 500m, cancelada: true);

        Assert.Equal(0m, cuota.Saldo);
        Assert.Equal("PAGADA", cuota.Estado);
    }

    [Fact]
    public void LaCuotaConPagosACuenta_DebeLaDiferencia()
    {
        var cuota = Cuota("A-1", 1, 500m, pagado: 200m);

        Assert.Equal(300m, cuota.Saldo);
        Assert.Equal("PARCIAL", cuota.Estado);
    }

    [Fact]
    public void ElDescuentoRebajaLoQueSeDebe_YElSaldoNuncaEsNegativo()
    {
        Assert.Equal(450m, Cuota("A-1", 1, 500m, descontado: 50m).Saldo);
        Assert.Equal(0m, Cuota("A-1", 1, 500m, pagado: 400m, descontado: 200m).Saldo);
    }

    [Fact]
    public void LaCuotaSinPagos_EsPendienteOVencidaSegunLaFecha()
    {
        Assert.Equal("PENDIENTE", Cuota("A-1", 1, 500m).Estado);
        Assert.Equal("VENCIDA", Cuota("A-1", 1, 500m, vencida: true).Estado);
        Assert.Equal("PARCIAL", Cuota("A-1", 1, 500m, pagado: 10m, vencida: true).Estado);
    }

    // ── Sumas de la ficha ───────────────────────────────────────────────────────────────────────

    [Fact]
    public void Resumir_ContratosRecibosYDeuda()
    {
        var contratos = new[]
        {
            Fila(1, 10, estado: "ACTUAL"),
            Fila(2, 11, estado: "VENCIDO"),
            Fila(3, 12, estado: "ANULADO"),
            Fila(4, 13, estado: "FUTURO"),
        };
        var recibos = new[]
        {
            Recibo("A-1", 10, soles: 500m),
            Recibo("A-1", 10, soles: 700m),
            Recibo("A-1", 10, dolares: 300m),
            Recibo("A-1", 10, soles: 999m, anulado: true),
        };
        var cuotas = new[]
        {
            Cuota("A-1", 10, 500m),
            Cuota("A-1", 10, 500m, pagado: 100m, vencida: true),
            Cuota("A-1", 10, 200m, moneda: Monedas.Dolares, vencida: true),
            Cuota("A-1", 10, 800m, pagado: 800m, cancelada: true),
        };

        var resumen = HistorialPersonas.Resumir(contratos, recibos, cuotas);

        Assert.Equal(4, resumen.Contratos);
        Assert.Equal(2, resumen.Vigentes);
        Assert.Equal(1, resumen.Anulados);
        Assert.Equal(3, resumen.Recibos);
        Assert.Equal(1, resumen.RecibosAnulados);
        Assert.Equal(1200m, resumen.CobradoSoles);
        Assert.Equal(300m, resumen.CobradoDolares);
        Assert.Equal(3, resumen.CuotasPendientes);
        Assert.Equal(900m, resumen.PendienteSoles);
        Assert.Equal(200m, resumen.PendienteDolares);
        Assert.Equal(400m, resumen.VencidoSoles);
        Assert.Equal(200m, resumen.VencidoDolares);
        Assert.Equal(0, resumen.CuotasHuerfanas);
        Assert.Equal(0, resumen.RecibosSinContrato);
    }

    [Fact]
    public void Resumir_LasCuotasDeUnContratoDadoDeBajaOQueNoEstaQuedanHuerfanas()
    {
        var contratos = new[] { Fila(1, 10, estado: "ACTUAL"), Fila(2, 11, estado: "DADO DE BAJA"), Fila(3, 12, estado: "ANULADO") };
        var cuotas = new[]
        {
            Cuota("A-1", 10, 500m),                         // contrato vivo
            Cuota("A-1", 11, 500m),                         // contrato dado de baja
            Cuota("A-1", 12, 500m),                         // contrato anulado
            Cuota("A-1", 99, 500m),                         // contrato que ya no está
            Cuota("A-1", null, 500m),                       // sin número de contrato
            Cuota("A-1", 11, 500m, pagado: 500m, cancelada: true), // cobrada: no es deuda
        };
        var recibos = new[] { Recibo("A-1", 10, soles: 1m), Recibo("A-1", null, soles: 1m), Recibo("A-1", 99, soles: 1m) };

        var resumen = HistorialPersonas.Resumir(contratos, recibos, cuotas);

        Assert.Equal(4, resumen.CuotasHuerfanas);
        Assert.Equal(2, resumen.RecibosSinContrato);
    }

    [Fact]
    public void Resumir_SinNada_EsTodoCero()
    {
        var resumen = HistorialPersonas.Resumir([], [], []);

        Assert.Equal(0, resumen.Contratos);
        Assert.Equal(0m, resumen.CobradoSoles);
        Assert.Equal(0m, resumen.PendienteSoles);
        Assert.Equal(0, resumen.CuotasHuerfanas);
    }

    [Fact]
    public void CobradoPorAnno_AgrupaPorAnnoSinContarLosAnulados_YVaDelMasRecienteAlMasAntiguo()
    {
        var recibos = new[]
        {
            Recibo("A-1", 1, soles: 100m, anno: 2025),
            Recibo("A-1", 1, soles: 50m, anno: 2025),
            Recibo("A-1", 1, dolares: 30m, anno: 2026),
            Recibo("A-1", 1, soles: 999m, anulado: true, anno: 2026),
        };

        var porAnno = HistorialPersonas.CobradoPorAnno(recibos);

        Assert.Equal([2026, 2025], porAnno.Select(a => a.Anno).ToArray());
        Assert.Equal(new HistorialAnual(2026, 1, 0m, 30m), porAnno[0]);
        Assert.Equal(new HistorialAnual(2025, 2, 150m, 0m), porAnno[1]);
    }

    [Fact]
    public void ConMovimientos_LeDaACadaContratoLoSuyo()
    {
        var contratos = new[] { Fila(1, 10, "A-1"), Fila(2, 11, "A-1"), Fila(3, null, "A-1"), Fila(4, 10, "B-2") };
        var recibos = new[]
        {
            Recibo(" a-1 ", 10, soles: 500m),                // la tienda se compara sin espacios ni mayúsculas
            Recibo("A-1", 10, dolares: 100m),
            Recibo("A-1", 10, soles: 999m, anulado: true),   // anulado: no cuenta
            Recibo("A-1", 11, soles: 70m),
            Recibo("B-2", 10, soles: 5m),
            Recibo("A-1", null, soles: 8m),                  // sin contrato: de ninguno
        };
        var cuotas = new[]
        {
            Cuota("A-1", 10, 300m, pagado: 100m),
            Cuota("A-1", 10, 40m, moneda: Monedas.Dolares),
            Cuota("A-1", 10, 500m, pagado: 500m, cancelada: true),
            Cuota("A-1", 11, 60m),
        };

        var resultado = HistorialPersonas.ConMovimientos(contratos, recibos, cuotas);

        Assert.Equal((500m, 100m, 200m, 40m), Dinero(resultado[0]));
        Assert.Equal((70m, 0m, 60m, 0m), Dinero(resultado[1]));
        Assert.Equal((0m, 0m, 0m, 0m), Dinero(resultado[2]));
        Assert.Equal((5m, 0m, 0m, 0m), Dinero(resultado[3]));
    }

    private static (decimal CobSoles, decimal CobDolares, decimal PenSoles, decimal PenDolares) Dinero(HistorialContrato c) =>
        (c.CobradoSoles, c.CobradoDolares, c.PendienteSoles, c.PendienteDolares);
}
