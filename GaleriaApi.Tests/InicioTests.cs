using GaleriaApi.Application.Interfaces;
using GaleriaApi.Application.Services;
using GaleriaApi.Domain.Services;
using Xunit;

namespace GaleriaApi.Tests;

/// <summary>Tablero de inicio: qué ve cada rol y qué tareas del mes marca.</summary>
public class InicioTests
{
    // Matrices de la migración 030.
    private static readonly IReadOnlySet<int> Cobranzas =
        SeccionesInicio.Leer("5,13,18,24,30,31,32,33,35,38,3013,4017");
    private static readonly IReadOnlySet<int> Contabilidad =
        SeccionesInicio.Leer("5,19,24,29,31,32,38,39,40,41,42,3013,4013,4014,4015,4016,4017,4019,4020,4021,4022,4023,4024,4025,4026,4027");
    private static readonly DateTime Hoy = new(2026, 9, 21);

    [Fact]
    public void El_claim_de_modulos_se_lee_aunque_venga_con_espacios_o_basura()
    {
        Assert.Equal(new HashSet<int> { 5, 13, 4017 }, SeccionesInicio.Leer(" 5, 13 ,x,,4017"));
        Assert.Empty(SeccionesInicio.Leer(null));
    }

    [Fact]
    public void El_operador_ve_caja_deudas_y_contratos_pero_no_lo_que_no_puede_resolver()
    {
        Assert.True(SeccionesInicio.Caja(Cobranzas, false));
        Assert.True(SeccionesInicio.Deudas(Cobranzas, false));
        Assert.True(SeccionesInicio.Contratos(Cobranzas, false));
        Assert.False(SeccionesInicio.AlquilerDelMes(Cobranzas, false));
        Assert.False(SeccionesInicio.EnergiaDelMes(Cobranzas, false));
        Assert.False(SeccionesInicio.TipoCambioDelDia(Cobranzas, false));
        Assert.False(SeccionesInicio.ImpuestoDelMes(Cobranzas, false));

        Assert.Empty(InicioService.ArmarPendientes(new AvanceMesInicio(), Hoy, Cobranzas, false));
    }

    [Fact]
    public void Contabilidad_ve_el_impuesto_el_tipo_de_cambio_y_el_mantenimiento()
    {
        var claves = InicioService.ArmarPendientes(new AvanceMesInicio(), Hoy, Contabilidad, false)
            .Select(p => p.Clave).ToList();
        Assert.Equal(["mantenimiento", "tipo-cambio", "impuesto"], claves);
    }

    [Fact]
    public void El_superadmin_ve_todo()
    {
        var vacio = new HashSet<int>();
        Assert.True(SeccionesInicio.Caja(vacio, true));
        Assert.Equal(5, InicioService.ArmarPendientes(new AvanceMesInicio(), Hoy, vacio, true).Count);
    }

    [Fact]
    public void Sin_contratos_el_alquiler_pide_registrarlos_y_con_cuotas_faltantes_queda_pendiente()
    {
        var vacio = new HashSet<int>();
        var sinContratos = InicioService.ArmarPendientes(new AvanceMesInicio(), Hoy, vacio, true)[0];
        Assert.Equal(("alquiler", "pendiente"), (sinContratos.Clave, sinContratos.Estado));
        Assert.Equal("/mantenimiento/padron-tiendas", sinContratos.Ruta);

        var faltan = InicioService.ArmarPendientes(
            new AvanceMesInicio { ContratosVigentes = 22, ConCuotaAlquiler = 20 }, Hoy, vacio, true)[0];
        Assert.Equal("pendiente", faltan.Estado);
        Assert.Contains("2 de 22", faltan.Detalle);

        var completo = InicioService.ArmarPendientes(
            new AvanceMesInicio { ContratosVigentes = 22, ConCuotaAlquiler = 22 }, Hoy, vacio, true)[0];
        Assert.Equal("ok", completo.Estado);
    }

    [Fact]
    public void Sin_contratos_la_energia_el_mantenimiento_y_el_impuesto_no_cuentan_como_pendientes()
    {
        // Así queda la base el primer día en producción: solo registrar contratos y el tipo de cambio.
        var vacio = new HashSet<int>();
        var lista = InicioService.ArmarPendientes(new AvanceMesInicio(), Hoy, vacio, true);
        Assert.Equal(["alquiler", "tipo-cambio"],
            lista.Where(p => p.Estado is "pendiente" or "alerta").Select(p => p.Clave).ToList());
        Assert.All(lista.Where(p => p.Clave is "energia" or "mantenimiento" or "impuesto"),
            p => Assert.Equal("info", p.Estado));

        // Con contratos, lo que falta generar vuelve a ser pendiente.
        var conContratos = InicioService.ArmarPendientes(
            new AvanceMesInicio { ContratosVigentes = 22, ConCuotaAlquiler = 22 }, Hoy, vacio, true);
        Assert.Equal(["energia", "mantenimiento", "tipo-cambio", "impuesto"],
            conContratos.Where(p => p.Estado == "pendiente").Select(p => p.Clave).ToList());
    }

    [Fact]
    public void El_impuesto_vencido_sin_pagar_es_una_alerta()
    {
        var vacio = new HashSet<int>();
        var vencido = InicioService.ArmarPendientes(new AvanceMesInicio
        {
            ImpuestoPeriodoExiste = true, ImpuestoFilas = 15, ImpuestoPagadas = 1,
            ImpuestoVencimiento = new DateTime(2026, 9, 17),
        }, Hoy, vacio, true).Single(p => p.Clave == "impuesto");
        Assert.Equal("alerta", vencido.Estado);
        Assert.Contains("14 de 15", vencido.Detalle);
        Assert.Equal("Impuesto de Agosto 2026", vencido.Titulo);

        var alDia = InicioService.ArmarPendientes(new AvanceMesInicio
        {
            ImpuestoPeriodoExiste = true, ImpuestoFilas = 15, ImpuestoPagadas = 15,
        }, Hoy, vacio, true).Single(p => p.Clave == "impuesto");
        Assert.Equal("ok", alDia.Estado);
    }

    [Fact]
    public void El_tipo_de_cambio_de_otro_dia_queda_pendiente()
    {
        var vacio = new HashSet<int>();
        var viejo = InicioService.ArmarPendientes(new AvanceMesInicio
        {
            TipoCambioFecha = new DateTime(2026, 7, 6), TipoCambioCompra = 3.392m, TipoCambioVenta = 3.403m,
        }, Hoy, vacio, true).Single(p => p.Clave == "tipo-cambio");
        Assert.Equal("pendiente", viejo.Estado);
        Assert.Contains("06/07/2026", viejo.Detalle);

        var deHoy = InicioService.ArmarPendientes(new AvanceMesInicio
        {
            TipoCambioFecha = Hoy, TipoCambioCompra = 3.38m, TipoCambioVenta = 3.39m,
        }, Hoy, vacio, true).Single(p => p.Clave == "tipo-cambio");
        Assert.Equal("ok", deHoy.Estado);
    }
}
