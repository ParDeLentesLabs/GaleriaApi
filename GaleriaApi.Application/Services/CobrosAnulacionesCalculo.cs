using GaleriaApi.Application.Dtos;

namespace GaleriaApi.Application.Services;

/// <summary>
/// El resumen del reporte «Cobros y Anulaciones»: de lo cobrado en el período, cuánto se anuló, por día, por concepto y por cajero, y qué
/// pasó con la deuda de cada anulado (si se volvió a cobrar). Son cuentas puras sobre los recibos que trae la consulta: se prueban sin base.
/// Los importes son lo que cada recibo mete (o habría metido) a la caja, con la regla única de ingresos.
/// </summary>
public static class CobrosAnulacionesCalculo
{
    public static CobrosAnulacionesDto Armar(CruceDatosDto datos, DateTime desde, DateTime hasta)
    {
        var recibos = datos.Recibos;
        var anulados = recibos.Where(r => r.Anulado).ToList();
        var detalle = anulados
            .Select(Mapear)
            .OrderByDescending(a => a.AnuladoEl ?? a.FechaAnulacion ?? a.Fecha)
            .ThenByDescending(a => a.MovimientoId)
            .ToList();

        var sinVolver = detalle.Where(a => a.EstadoCobro is EstadosCobro.SinCobrar or EstadosCobro.EnParte).ToList();

        // Agrupado por día por si la consulta trajera dos filas del mismo día (Movimiento.FechaAnu es date, pero un dato con hora no debe tumbar el reporte).
        var anulacionesPorDia = datos.AnulacionesPorDia.GroupBy(a => a.Dia.Date).ToDictionary(g => g.Key, g => g.Sum(a => a.Cantidad));

        var porDia = recibos
            .GroupBy(r => r.Fecha.Date)
            .Select(g => Fila(g.Key.ToString("yyyy-MM-dd"), g.Key, g.ToList(), anulacionesPorDia.GetValueOrDefault(g.Key)))
            .Concat(anulacionesPorDia.Keys
                .Where(d => recibos.All(r => r.Fecha.Date != d))
                .Select(d => Fila(d.ToString("yyyy-MM-dd"), d, [], anulacionesPorDia[d])))
            .OrderBy(f => f.Fecha)
            .ToList();

        return new CobrosAnulacionesDto
        {
            Desde = desde.Date,
            Hasta = hasta.Date,
            Emitidos = Importe(recibos),
            Vigentes = Importe(recibos.Where(r => !r.Anulado)),
            Anulados = Importe(anulados),
            PorcentajeAnulado = Porcentaje(anulados.Count, recibos.Count),
            SinVolverACobrar = new ImporteCajaDto(
                sinVolver.Count,
                sinVolver.Sum(a => a.IngresoSoles),
                sinVolver.Sum(a => a.IngresoDolares)),
            AnulacionesHechasEnElPeriodo = datos.AnulacionesPorDia.Sum(a => a.Cantidad),
            AnulacionesDeCobrosAnteriores = datos.AnulacionesPorDia.Sum(a => a.DeCobrosAnteriores),
            PorDia = porDia,
            PorConcepto = recibos
                .GroupBy(r => string.IsNullOrWhiteSpace(r.Grupo) ? "(sin concepto)" : r.Grupo.Trim().ToUpperInvariant())
                .Select(g => Fila(g.Key, null, g.ToList(), 0))
                .OrderByDescending(f => f.Emitidos.Cantidad).ThenBy(f => f.Etiqueta)
                .ToList(),
            PorCajero = recibos
                .GroupBy(r => string.IsNullOrWhiteSpace(r.Cajero) ? "(sin usuario)" : r.Cajero.Trim())
                .Select(g => Fila(g.Key, null, g.ToList(), 0))
                .OrderByDescending(f => f.Emitidos.Cantidad).ThenBy(f => f.Etiqueta)
                .ToList(),
            RecibosAnulados = detalle,
        };
    }

    /// <summary>
    /// Qué pasó con la deuda de un recibo anulado: sin cuotas no se sabe (adelanto o contrato sin cuotas); con cuotas, si todas
    /// volvieron a cobrarse del todo, si se cobró algo (alguna cuota completa o un pago a cuenta de otro recibo vigente) o si nada.
    /// </summary>
    public static string EstadoCobro(int cuotas, int cobradasDeNuevo, bool hayPagosPosteriores = false)
    {
        if (cuotas <= 0) return EstadosCobro.SinCuotas;
        if (cobradasDeNuevo >= cuotas) return EstadosCobro.VueltoACobrar;
        return cobradasDeNuevo > 0 || hayPagosPosteriores ? EstadosCobro.EnParte : EstadosCobro.SinCobrar;
    }

    public static decimal Porcentaje(int parte, int total)
        => total <= 0 ? 0m : Math.Round(100m * parte / total, 1, MidpointRounding.AwayFromZero);

    private static ImporteCajaDto Importe(IEnumerable<ReciboCruceDto> recibos)
    {
        var lista = recibos as IReadOnlyCollection<ReciboCruceDto> ?? recibos.ToList();
        return new ImporteCajaDto(lista.Count, lista.Sum(r => r.IngresoSoles), lista.Sum(r => r.IngresoDolares));
    }

    private static CruceFilaDto Fila(string etiqueta, DateTime? fecha, IReadOnlyList<ReciboCruceDto> recibos, int anulacionesDelDia)
    {
        var anulados = recibos.Where(r => r.Anulado).ToList();
        return new CruceFilaDto
        {
            Etiqueta = etiqueta,
            Fecha = fecha,
            Emitidos = Importe(recibos),
            Vigentes = Importe(recibos.Where(r => !r.Anulado)),
            Anulados = Importe(anulados),
            PorcentajeAnulado = Porcentaje(anulados.Count, recibos.Count),
            AnulacionesDelDia = anulacionesDelDia,
        };
    }

    private static CobroAnuladoCruceDto Mapear(ReciboCruceDto r) => new()
    {
        MovimientoId = r.MovimientoId,
        Recibo = r.Recibo,
        Fecha = r.Fecha,
        FechaAnulacion = r.FechaAnulacion,
        AnuladoEl = r.AnuladoEl,
        AnuladoPor = r.AnuladoPor,
        Motivo = r.Motivo,
        Tienda = r.Tienda,
        Reg = r.Reg,
        Grupo = r.Grupo,
        Afiliado = r.Afiliado,
        Cajero = r.Cajero,
        Moneda = r.Moneda,
        Monto = r.Monto,
        IngresoSoles = r.IngresoSoles,
        IngresoDolares = r.IngresoDolares,
        Periodo = r.Periodo,
        Cuotas = r.Cuotas,
        CuotasCobradasDeNuevo = r.CuotasCobradasDeNuevo,
        EstadoCobro = EstadoCobro(r.Cuotas, r.CuotasCobradasDeNuevo, !string.IsNullOrEmpty(r.CobradoDeNuevoCon)),
        CobradoDeNuevoCon = r.CobradoDeNuevoCon,
    };
}
