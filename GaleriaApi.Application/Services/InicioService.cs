using GaleriaApi.Application.Dtos;
using GaleriaApi.Application.Interfaces;
using GaleriaApi.Domain.Interfaces.Repositories;
using GaleriaApi.Domain.Services;

namespace GaleriaApi.Application.Services;

/// <summary>
/// El tablero de inicio: lo que pasó hoy y en el mes, lo que se debe y lo que falta hacer.
/// Las cifras salen de las mismas consultas que Movimiento de Caja, Lista de Deudores y Fechas
/// de Vencimiento, para que el tablero y los reportes digan lo mismo.
/// </summary>
public sealed class InicioService : IInicioService
{
    private static readonly string[] Meses =
    [
        "", "Enero", "Febrero", "Marzo", "Abril", "Mayo", "Junio",
        "Julio", "Agosto", "Setiembre", "Octubre", "Noviembre", "Diciembre",
    ];

    private readonly IInicioRepository _inicio;
    private readonly IReportesRepository _reportes;
    private readonly ICobranzaRepository _cobranza;

    public InicioService(IInicioRepository inicio, IReportesRepository reportes, ICobranzaRepository cobranza)
    {
        _inicio = inicio;
        _reportes = reportes;
        _cobranza = cobranza;
    }

    public async Task<InicioResumenDto> ObtenerResumenAsync(
        int empresaId, IReadOnlySet<int> modulos, bool superAdmin, CancellationToken ct = default)
    {
        var hoy = HoraPeru.Hoy();
        var primerDia = new DateTime(hoy.Year, hoy.Month, 1);

        var avance = await _inicio.ObtenerAvanceMesAsync(empresaId, hoy.Year, hoy.Month, hoy, ct);

        InicioCajaDto? caja = null;
        if (SeccionesInicio.Caja(modulos, superAdmin))
        {
            var reporte = await _reportes.ObtenerCajaAsync(empresaId, primerDia, hoy, null, null, false, false, ct);
            caja = ArmarCaja(reporte, hoy);
        }

        InicioDeudasDto? deudas = null;
        if (SeccionesInicio.Deudas(modulos, superAdmin))
        {
            var deudores = await _cobranza.ObtenerDeudoresAsync(empresaId, string.Empty, false, ct);
            var tc = avance.TipoCambioCompra is > 0 ? avance.TipoCambioCompra.Value : 1m;
            var conDeuda = deudores.Where(d => d.Soles > 0 || d.Dolares > 0).ToList();
            deudas = new InicioDeudasDto
            {
                Inquilinos = conDeuda.Count,
                Soles = conDeuda.Sum(d => d.Soles),
                Dolares = conDeuda.Sum(d => d.Dolares),
                // El orden mezcla monedas al tipo de cambio del día solo para elegir los mayores.
                Mayores = conDeuda
                    .OrderByDescending(d => d.Soles + d.Dolares * tc)
                    .Take(5)
                    .Select(d => new InicioDeudorDto
                    {
                        Tienda = d.Puesto,
                        Piso = d.Piso ?? string.Empty,
                        Nombre = d.Nombre ?? string.Empty,
                        Soles = d.Soles,
                        Dolares = d.Dolares,
                    })
                    .ToList(),
            };
        }

        InicioContratosDto? contratos = null;
        if (SeccionesInicio.Contratos(modulos, superAdmin))
        {
            var ocupacion = await _inicio.ObtenerOcupacionAsync(empresaId, hoy, ct);
            var vencimientos = await _reportes.ObtenerFechasVencimientoAsync(empresaId, 30, true, ct);
            var proximos = vencimientos
                .Where(v => v.DiasRestantes is >= 0 and <= 30)
                .OrderBy(v => v.DiasRestantes)
                .ToList();
            var ocupadas = Math.Min(ocupacion.Ocupadas, ocupacion.Tiendas);
            contratos = new InicioContratosDto
            {
                Tiendas = ocupacion.Tiendas,
                Ocupadas = ocupadas,
                Ocupacion = ocupacion.Tiendas > 0 ? Math.Round(ocupadas * 100m / ocupacion.Tiendas, 1) : 0m,
                PorVencer = proximos.Count,
                VencidosSinRenovar = ocupacion.VencidosSinRenovar,
                Proximos = proximos.Take(5).Select(v => new InicioVencimientoDto
                {
                    Tienda = v.Tienda,
                    Nombre = v.Nombre,
                    Fecha = v.FechaVencimiento,
                    Dias = v.DiasRestantes,
                }).ToList(),
            };
        }

        return new InicioResumenDto
        {
            Hoy = hoy,
            Anio = hoy.Year,
            Mes = hoy.Month,
            NombreMes = Meses[hoy.Month],
            Caja = caja,
            Deudas = deudas,
            Contratos = contratos,
            Pendientes = ArmarPendientes(avance, hoy, modulos, superAdmin),
        };
    }

    private static InicioCajaDto ArmarCaja(CajaReporteDto reporte, DateTime hoy)
    {
        var movs = reporte.Movimientos.Where(m => !m.Anulado).ToList();
        var deHoy = movs.Where(m => m.Fecha.Date == hoy.Date && m.Tipo == "INGRESO").ToList();
        return new InicioCajaDto
        {
            HoyIngresoSoles = deHoy.Sum(m => m.IngresoSoles),
            HoyIngresoDolares = deHoy.Sum(m => m.IngresoDolares),
            HoyRecibos = deHoy.Select(m => m.Recibo).Distinct().Count(),
            MesIngresoSoles = movs.Sum(m => m.IngresoSoles),
            MesIngresoDolares = movs.Sum(m => m.IngresoDolares),
            MesSalidaSoles = movs.Sum(m => m.SalidaSoles),
            MesSalidaDolares = movs.Sum(m => m.SalidaDolares),
            SaldoSoles = reporte.SaldoAnteriorSoles + movs.Sum(m => m.IngresoSoles - m.SalidaSoles),
            SaldoDolares = reporte.SaldoAnteriorDolares + movs.Sum(m => m.IngresoDolares - m.SalidaDolares),
            Ultimos = movs
                .OrderByDescending(m => m.Fecha)
                .ThenByDescending(m => m.MovimientoId)
                .Take(6)
                .Select(m =>
                {
                    var ingreso = m.Tipo == "INGRESO";
                    var soles = ingreso ? m.IngresoSoles : m.SalidaSoles;
                    var dolares = ingreso ? m.IngresoDolares : m.SalidaDolares;
                    return new InicioMovimientoDto
                    {
                        Fecha = m.Fecha,
                        Recibo = m.Recibo,
                        Tipo = m.Tipo,
                        Tienda = m.Tienda,
                        Descripcion = string.IsNullOrWhiteSpace(m.Nombre) ? m.Concepto : m.Nombre,
                        Moneda = dolares != 0 && soles == 0 ? "DOLARES" : "SOLES",
                        Monto = dolares != 0 && soles == 0 ? dolares : soles,
                    };
                })
                .ToList(),
        };
    }

    /// <summary>
    /// Las tareas del mes que el usuario puede resolver: generar el alquiler, la energía y el
    /// mantenimiento del mes, tener el tipo de cambio del día y declarar y pagar el impuesto del
    /// mes anterior. Pública para las pruebas.
    /// </summary>
    public static IReadOnlyList<InicioPendienteDto> ArmarPendientes(
        AvanceMesInicio a, DateTime hoy, IReadOnlySet<int> modulos, bool superAdmin)
    {
        var mes = Meses[hoy.Month];
        var lista = new List<InicioPendienteDto>();
        // Sin contratos (el primer día en producción) lo único por hacer es registrarlos: la energía,
        // el mantenimiento y el impuesto se cargan a los contratos y no cuentan como pendientes.
        var sinContratos = a.ContratosVigentes == 0;
        const string esperaContratos = "Se genera cuando haya contratos vigentes.";

        if (SeccionesInicio.AlquilerDelMes(modulos, superAdmin))
        {
            var faltan = a.ContratosVigentes - a.ConCuotaAlquiler;
            lista.Add(sinContratos
                ? Pendiente("alquiler", $"Alquiler de {mes}", "No hay contratos vigentes: regístralos en Padrón de Tiendas.",
                    "pendiente", "/mantenimiento/padron-tiendas")
                : faltan > 0
                    ? Pendiente("alquiler", $"Alquiler de {mes}",
                        $"Faltan las cuotas de {faltan} de {a.ContratosVigentes} contrato(s) vigentes.",
                        "pendiente", "/comprobantes/deuda-alquiler")
                    : Pendiente("alquiler", $"Alquiler de {mes}",
                        $"Los {a.ContratosVigentes} contratos vigentes tienen su cuota.", "ok", "/comprobantes/deuda-alquiler"));
        }

        if (SeccionesInicio.EnergiaDelMes(modulos, superAdmin))
        {
            lista.Add(a.TiendasEnergia > 0
                ? Pendiente("energia", $"Energía de {mes}", $"Generada para {a.TiendasEnergia} tienda(s).", "ok",
                    "/comprobantes/deuda-energia-electrica")
                : sinContratos
                    ? Pendiente("energia", $"Energía de {mes}", esperaContratos, "info", "/comprobantes/deuda-energia-electrica")
                    : Pendiente("energia", $"Energía de {mes}", "Todavía no se generó la deuda de energía del mes.",
                        "pendiente", "/comprobantes/deuda-energia-electrica"));
        }

        if (SeccionesInicio.MantenimientoDelMes(modulos, superAdmin))
        {
            lista.Add(a.TiendasMantenimiento > 0
                ? Pendiente("mantenimiento", $"Mantenimiento de {mes}", $"Generado para {a.TiendasMantenimiento} tienda(s).",
                    "ok", "/comprobantes/gastos-mantenimiento")
                : sinContratos
                    ? Pendiente("mantenimiento", $"Mantenimiento de {mes}", esperaContratos, "info", "/comprobantes/gastos-mantenimiento")
                    : Pendiente("mantenimiento", $"Mantenimiento de {mes}", "Todavía no se generó el mantenimiento del mes.",
                        "pendiente", "/comprobantes/gastos-mantenimiento"));
        }

        if (SeccionesInicio.TipoCambioDelDia(modulos, superAdmin))
        {
            var esDeHoy = a.TipoCambioFecha?.Date == hoy.Date;
            lista.Add(esDeHoy
                ? Pendiente("tipo-cambio", "Tipo de cambio de hoy",
                    FormattableString.Invariant($"Compra {a.TipoCambioCompra:0.000} · venta {a.TipoCambioVenta:0.000}."),
                    "ok", "/mantenimiento/tipo-cambio")
                : Pendiente("tipo-cambio", "Tipo de cambio de hoy",
                    a.TipoCambioFecha is null
                        ? "No hay ningún tipo de cambio registrado."
                        : FormattableString.Invariant($"El último es del {a.TipoCambioFecha:dd/MM/yyyy} (compra {a.TipoCambioCompra:0.000})."),
                    "pendiente", "/mantenimiento/tipo-cambio"));
        }

        if (SeccionesInicio.ImpuestoDelMes(modulos, superAdmin))
        {
            var anterior = hoy.AddMonths(-1);
            var titulo = $"Impuesto de {Meses[anterior.Month]} {anterior.Year}";
            var vence = a.ImpuestoVencimiento is { } v ? FormattableString.Invariant($" Vence el {v:dd/MM/yyyy}.") : string.Empty;
            var sinPagar = a.ImpuestoFilas - a.ImpuestoPagadas;

            if (!a.ImpuestoPeriodoExiste && sinContratos)
                lista.Add(Pendiente("impuesto", titulo, "Sin contratos vigentes no hay impuesto que declarar.", "info",
                    "/impuestos/periodos"));
            else if (!a.ImpuestoPeriodoExiste)
                lista.Add(Pendiente("impuesto", titulo, "Falta crear el período y generar la declaración.", "pendiente",
                    "/impuestos/periodos"));
            else if (a.ImpuestoFilas == 0)
                lista.Add(Pendiente("impuesto", titulo, "El período está creado pero sin grabar." + vence, "pendiente",
                    "/impuestos/generar"));
            else if (sinPagar > 0)
                lista.Add(Pendiente("impuesto", titulo,
                    $"{sinPagar} de {a.ImpuestoFilas} tienda(s) sin el pago registrado." + vence,
                    a.ImpuestoVencimiento is { } venc && venc.Date < hoy.Date ? "alerta" : "pendiente", "/impuestos/sunat"));
            else
                lista.Add(Pendiente("impuesto", titulo, $"Las {a.ImpuestoFilas} tiendas tienen el pago registrado.", "ok",
                    "/impuestos/sunat"));
        }

        return lista;
    }

    private static InicioPendienteDto Pendiente(string clave, string titulo, string detalle, string estado, string ruta) =>
        new() { Clave = clave, Titulo = titulo, Detalle = detalle, Estado = estado, Ruta = ruta };
}
