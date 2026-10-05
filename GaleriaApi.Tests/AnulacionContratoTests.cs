using GaleriaApi.Application.Dtos;
using GaleriaApi.Domain.Entities;
using GaleriaApi.Domain.Services;
using Xunit;

namespace GaleriaApi.Tests;

/// <summary>
/// N-01: un contrato sin cobros se anula quitando sus cuotas pendientes (y avisando qué pasará); con cobros no se anula y se
/// explica qué hacer antes. Las reglas son puras: aquí se prueban sin base.
/// </summary>
public sealed class AnulacionContratoTests
{
    private static ResumenAnulacionContrato Resumen(
        string situacion = "ACTUAL",
        IReadOnlyList<CuotaPorQuitar>? cuotas = null,
        int cargos = 0,
        int recibos = 0,
        decimal recibosSoles = 0m,
        decimal recibosDolares = 0m,
        int cobradas = 0,
        int conPago = 0,
        int conDescuento = 0,
        bool yaAnulado = false,
        int adendas = 0,
        int? renovadoDe = null,
        int? renovadoPor = null,
        int? otroReg = null,
        string? otraSituacion = null,
        DateTime? otroInicio = null,
        string inquilino = "Comercial Los Andes") => new()
    {
        PadronId = 7,
        Reg = 1234,
        Tienda = "101",
        Inquilino = inquilino,
        Situacion = situacion,
        FechaInicio = new DateTime(2026, 1, 1),
        FechaFin = new DateTime(2026, 12, 31),
        PagoMensual = 1500m,
        Moneda = "SOLES",
        YaAnulado = yaAnulado,
        Cuotas = cuotas ?? [],
        CargosCuentaCorriente = Enumerable.Range(1, cargos).ToList(),
        RecibosVigentes = recibos,
        RecibosSoles = recibosSoles,
        RecibosDolares = recibosDolares,
        CuotasCobradas = cobradas,
        CuotasConPagoACuenta = conPago,
        CuotasConDescuento = conDescuento,
        Adendas = adendas,
        RegRenovadoDe = renovadoDe,
        RegRenovadoPor = renovadoPor,
        RegOtroContrato = otroReg,
        SituacionOtroContrato = otraSituacion,
        InicioOtroContrato = otroInicio,
    };

    private static List<CuotaPorQuitar> Cuotas(int cuantas, decimal importe = 1500m, string moneda = "SOLES")
        => Enumerable.Range(1, cuantas).Select(i => new CuotaPorQuitar(100 + i, "ALQUILER", i, 2026, importe, moneda)).ToList();

    [Fact]
    public void SinCobros_SePuedeAnular_YSeDiceQueSeQuita()
    {
        var e = ReglasAnulacionContrato.Evaluar(Resumen(cuotas: Cuotas(12)));

        Assert.True(e.PuedeAnular);
        Assert.Empty(e.Impedimentos);
        Assert.Contains(e.Efectos, x => x.Contains("12 cuotas pendientes") && x.Contains("S/ 18,000.00") && x.Contains("no queda deuda"));
    }

    [Fact]
    public void LasCuotasEnDolares_SeSumanAparte()
    {
        var cuotas = Cuotas(6).Concat([new CuotaPorQuitar(900, "MANTENIMIENTO", 1, 2026, 200m, "DOLARES")]).ToList();

        var e = ReglasAnulacionContrato.Evaluar(Resumen(cuotas: cuotas));

        Assert.Contains(e.Efectos, x => x.Contains("S/ 9,000.00 y US$ 200.00"));
    }

    [Fact]
    public void SinDeuda_DiceQueNoHayNadaQueQuitar()
    {
        var e = ReglasAnulacionContrato.Evaluar(Resumen());

        Assert.True(e.PuedeAnular);
        Assert.Contains(e.Efectos, x => x.Contains("No tiene cuotas ni cargos pendientes"));
    }

    [Fact]
    public void LosCargosDeLaCuentaCorriente_SeAvisanTambien()
    {
        var e = ReglasAnulacionContrato.Evaluar(Resumen(cuotas: Cuotas(2), cargos: 3));

        Assert.Contains(e.Efectos, x => x.Contains("3 cargos sin cobrar de la cuenta corriente"));
    }

    [Fact]
    public void ConRecibosVigentes_NoSeAnula_YSeDiceQueHacerPrimero()
    {
        var e = ReglasAnulacionContrato.Evaluar(Resumen(cuotas: Cuotas(3), recibos: 2, recibosSoles: 3000m, cobradas: 2));

        Assert.False(e.PuedeAnular);
        Assert.Empty(e.Efectos);
        var texto = Assert.Single(e.Impedimentos);
        Assert.Contains("2 recibos de cobro vigentes", texto);
        Assert.Contains("S/ 3,000.00", texto);
        Assert.Contains("Anulación de Recibos", texto);
        Assert.Contains("VENCIDO", texto);
    }

    [Fact]
    public void ConPagosACuentaODescuentos_NoSeAnula_NiSeDuplicaElAvisoDeCobros()
    {
        var e = ReglasAnulacionContrato.Evaluar(Resumen(conPago: 1, conDescuento: 2, cobradas: 0));

        Assert.False(e.PuedeAnular);
        Assert.Equal(2, e.Impedimentos.Count);
        Assert.Contains(e.Impedimentos, x => x.Contains("1 cuota con un pago a cuenta"));
        Assert.Contains(e.Impedimentos, x => x.Contains("2 cuotas con descuentos aplicados") && x.Contains("Descuentos"));
    }

    [Fact]
    public void UnaCuotaCobradaSinRecibo_TambienLoImpide()
    {
        var e = ReglasAnulacionContrato.Evaluar(Resumen(cobradas: 1));

        Assert.False(e.PuedeAnular);
        Assert.Contains("1 cuota cobrada", Assert.Single(e.Impedimentos));
    }

    [Fact]
    public void UnContratoYaAnulado_NoSeAnulaOtraVez()
    {
        var e = ReglasAnulacionContrato.Evaluar(Resumen(yaAnulado: true));

        Assert.False(e.PuedeAnular);
        Assert.Contains("ya está anulado", Assert.Single(e.Impedimentos));
    }

    [Fact]
    public void ElContratoVigente_SinOtro_DejaLaTiendaLibre()
    {
        var e = ReglasAnulacionContrato.Evaluar(Resumen("ACTUAL"));

        Assert.Contains(e.Efectos, x => x.Contains("La tienda 101 queda LIBRE"));
    }

    [Fact]
    public void ElContratoVigente_ConUnoAFuturo_DejaLaTiendaSinContratoHastaQueEmpiece()
    {
        var e = ReglasAnulacionContrato.Evaluar(Resumen("ACTUAL", otroReg: 2222, otraSituacion: "FUTURO", otroInicio: new DateTime(2027, 1, 1)));

        Assert.Contains(e.Efectos, x => x.Contains("sin contrato vigente hasta que empiece el contrato a futuro (Reg 2222) el 01/01/2027"));
        Assert.DoesNotContain(e.Efectos, x => x.Contains("queda LIBRE"));
    }

    [Fact]
    public void ElContratoAFuturo_NoCambiaLaTienda()
    {
        var e = ReglasAnulacionContrato.Evaluar(Resumen("FUTURO", otroReg: 999, otraSituacion: "ACTUAL"));

        Assert.Contains(e.Efectos, x => x.Contains("sigue con su contrato vigente (Reg 999)"));
    }

    [Fact]
    public void ElContratoVencido_NoCambiaLaTienda()
    {
        var e = ReglasAnulacionContrato.Evaluar(Resumen("VENCIDO"));

        Assert.Contains(e.Efectos, x => x.Contains("ya no estaba vigente"));
    }

    [Fact]
    public void UnaRenovacion_DiceQueElAnteriorSigueVencido_YPuedeRenovarseOtraVez()
    {
        var e = ReglasAnulacionContrato.Evaluar(Resumen(renovadoDe: 500));

        Assert.Contains(e.Efectos, x => x.Contains("renovación del Reg 500") && x.Contains("sigue VENCIDO"));
    }

    [Fact]
    public void ElContratoSiguiente_NoSeToca()
    {
        var e = ReglasAnulacionContrato.Evaluar(Resumen("VENCIDO", renovadoPor: 700, adendas: 2));

        Assert.Contains(e.Efectos, x => x.Contains("contrato siguiente (Reg 700) no se toca"));
        Assert.Contains(e.Efectos, x => x.Contains("2 adendas quedan en el historial"));
    }

    [Fact]
    public void SiempreSeDice_QueQuedaRegistrado_YQueNoSePuedeReabrir()
    {
        var e = ReglasAnulacionContrato.Evaluar(Resumen());

        Assert.Contains(e.Efectos, x => x.Contains("ANULADO") && x.Contains("quién lo anuló, cuándo y por qué") && x.Contains("no se puede reabrir"));
    }

    [Fact]
    public void ElDto_TraeElResumenParaLaPantalla()
    {
        var resumen = Resumen(cuotas: Cuotas(40));
        var dto = AnulacionContratoDto.Desde(resumen, ReglasAnulacionContrato.Evaluar(resumen));

        Assert.True(dto.PuedeAnular);
        Assert.Equal(40, dto.CuotasTotal);
        Assert.Equal(36, dto.Cuotas.Count);
        Assert.Equal("01/2026", dto.Cuotas[0].Periodo);
        Assert.Equal(60000m, dto.TotalSoles);
        Assert.Equal(0m, dto.TotalDolares);
        Assert.Equal("101", dto.Tienda);
    }

    [Fact]
    public void ElMotivo_TieneMedida()
    {
        Assert.Equal(10, ReglasAnulacionContrato.MotivoMinimo);
        Assert.Equal(400, ReglasAnulacionContrato.MotivoMaximo);
    }
}
