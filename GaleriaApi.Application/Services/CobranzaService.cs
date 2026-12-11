using GaleriaApi.Application.Dtos;
using GaleriaApi.Application.Interfaces;
using GaleriaApi.Domain.Entities;
using GaleriaApi.Domain.Interfaces.Repositories;
using GaleriaApi.Domain.Services;
using GaleriaApi.Domain.Interfaces.Repositories.Auth;

namespace GaleriaApi.Application.Services;

public sealed class CobranzaService : ICobranzaService
{
    private readonly ICobranzaRepository _cobranzaRepository;
    private readonly IEmpresaRepository _empresaRepository;
    private readonly ITipoCambioDiaRepository _tipoCambioDiaRepository;
    private readonly ICajaCierreService _caja;

    public CobranzaService(
        ICobranzaRepository cobranzaRepository,
        IEmpresaRepository empresaRepository,
        ITipoCambioDiaRepository tipoCambioDiaRepository,
        ICajaCierreService caja)
    {
        _cobranzaRepository = cobranzaRepository;
        _empresaRepository = empresaRepository;
        _tipoCambioDiaRepository = tipoCambioDiaRepository;
        _caja = caja;
    }

    private const decimal MontoMaximo = 99_999_999.99m;
    private const int CuotasMaximas = 500;

    public async Task<CobranzaResultDto> RegistrarPagoAsync(
        int usuarioId,
        int empresaId,
        RegistrarCobranzaDto dto,
        string usuario,
        bool puedeElegirFecha,
        CancellationToken cancellationToken = default)
    {
        await ValidarAccesoEmpresaAsync(usuarioId, empresaId);

        // El servidor está en UTC: sin esto un cobro de las 19:00 de Lima en adelante
        // quedaba con la fecha de mañana.
        var fecha = ReglasCobro.ResolverFecha(dto.Fecha, HoraPeru.Hoy(), puedeElegirFecha);

        // Caja cerrada (a mano o a medianoche): solo la administración, con motivo (queda como «caja reabierta»).
        var motivoCaja = await _caja.VerificarAsync(empresaId, fecha, puedeElegirFecha, dto.MotivoCajaCerrada, "cobrar", cancellationToken);

        if (string.IsNullOrWhiteSpace(dto.Tienda))
            throw new ArgumentException("La tienda es obligatoria.");

        if (dto.Monto <= 0)
            throw new ArgumentException("El monto del pago debe ser mayor a cero.");

        if (dto.ClavePedido is { } claveP && (claveP.Trim().Length > 64 || claveP.Trim().Any(ch => !(char.IsAsciiLetterOrDigit(ch) || ch == '-'))))
            throw new ArgumentException("La clave del pedido no es válida.");

        // Un monto enorme desbordaba la conversión a soles (500, B-44) y una lista sin fin de cuotas armaba consultas
        // gigantes mientras se tiene tomada la numeración de recibos (B-46). Ningún cobro real se acerca a esto.
        if (dto.Monto > MontoMaximo || dto.MontoSoles > MontoMaximo)
            throw new ArgumentException($"El monto del pago no puede pasar de {MontoMaximo:N2}.");
        if ((dto.DeudaIds?.Count ?? 0) > CuotasMaximas || (dto.PagosCuota?.Count ?? 0) > CuotasMaximas)
            throw new ArgumentException($"Un cobro aplica como mucho {CuotasMaximas} cuotas.");

        var grupoValido = dto.Grupo?.ToUpperInvariant();
        if (grupoValido != "ALQUILER" && grupoValido != "MANTENIMIENTO")
            throw new ArgumentException("El grupo debe ser ALQUILER o MANTENIMIENTO.");

        // El tipo de cambio de un cobro en dolares NO lo decide la pantalla: manda el que la
        // oficina cargo ese dia en Mantenimiento -> Tipo de Cambio. El recibo se queda con el id
        // de ese valor, asi que la conversion se puede rehacer aunque despues lo corrijan.
        decimal tipoCambio = 0m;
        decimal montoSoles = 0m;
        int? tipoCambioDiaId = null;

        if (Monedas.EsDolares(dto.Moneda))
        {
            var delDia = await _tipoCambioDiaRepository.ObtenerVigenteAsync(empresaId, fecha, cancellationToken)
                ?? throw new ArgumentException(
                    $"Falta el tipo de cambio del {fecha:dd/MM/yyyy}: cargalo en Mantenimiento -> Tipo de Cambio antes de cobrar en dolares.");

            tipoCambio      = delDia.Valor;
            tipoCambioDiaId = delDia.TipoCambioDiaId;

            // El equivalente en soles solo se guarda cuando el inquilino paga en soles una deuda
            // en dolares (asi entra a la caja de soles, como en FoxPro).
            montoSoles = dto.MontoSoles > 0
                ? ReglasTipoCambioDia.Redondear2(dto.MontoSoles)
                : 0m;

            // Y tiene que salir del tipo de cambio del dia: antes se grababa lo que mandara la pantalla (US$ 10 = S/ 1,00).
            // Se admite el redondeo de pasar soles a dolares (medio centavo de dolar por el tipo de cambio) (B-06).
            if (montoSoles > 0 && ReglasTipoCambioDia.MotivoSolesQueNoCorresponden(dto.Monto, tipoCambio, montoSoles) is { } motivo)
                throw new ArgumentException(motivo);
        }

        IReadOnlyList<PagoCuotaAsignacion>? asignaciones = null;
        if (dto.PagosCuota is { Count: > 0 })
        {
            var utiles = dto.PagosCuota.Where(p => p.Monto > 0).ToList();
            if (utiles.Any(p => p.DeudaId <= 0))
                throw new ArgumentException("Hay una cuota sin identificar en el detalle del pago.");

            var totalAsignado = utiles.Sum(p => p.Monto);
            if (totalAsignado - dto.Monto > 0.005m)
                throw new ArgumentException(
                    "La suma de los importes por cuota no puede superar el monto del pago.");

            asignaciones = utiles
                .Select(p => new PagoCuotaAsignacion(p.DeudaId, p.Monto))
                .ToList();
        }

        var (movimientoId, recibo, monedaFinal, afiliadoFinal) = await _cobranzaRepository.RegistrarPagoAsync(
            empresaId: empresaId,
            tienda: dto.Tienda.Trim(),
            reg: dto.Reg,
            grupo: grupoValido,
            monto: dto.Monto,
            moneda: dto.Moneda,
            tipoCambio: tipoCambio,
            montoSoles: montoSoles,
            tipoCambioDiaId: tipoCambioDiaId,
            obs: dto.Obs,
            dni: dto.Dni,
            afiliado: dto.Inquilino,
            piso: dto.Piso,
            fInicio: dto.FInicio,
            fFinal: dto.FFinal,
            fechaMod: dto.FechaMod,
            usuario: usuario,
            fecha: fecha,
            aceptarSinSaldo: dto.AceptarSinSaldo,
            deudaIds: dto.DeudaIds,
            asignaciones: asignaciones,
            cancellationToken: cancellationToken,
            clavePedido: dto.ClavePedido,
            nota: dto.Nota);

        if (motivoCaja is not null)
            await _caja.RegistrarReaperturaAsync(empresaId, fecha, "COBRO", recibo, motivoCaja, usuarioId, usuario, cancellationToken);

        return new CobranzaResultDto
        {
            MovimientoId = movimientoId,
            Recibo       = recibo,
            Tienda       = dto.Tienda,
            Grupo        = grupoValido,
            Monto        = dto.Monto,
            // Moneda y nombre definitivos (los impone el repositorio desde el contrato)
            Moneda       = monedaFinal,
            Afiliado     = afiliadoFinal,
            Fecha        = fecha,
        };
    }

    public async Task<IReadOnlyList<MovimientoDto>> ListarMovimientosAsync(
        int usuarioId,
        int empresaId,
        string tienda,
        string? grupo,
        CancellationToken cancellationToken = default)
    {
        await ValidarAccesoEmpresaAsync(usuarioId, empresaId);

        var items = await _cobranzaRepository.ListarMovimientosAsync(
            empresaId, tienda, grupo, cancellationToken);

        return items.Select(MapToDto).ToList();
    }

    public async Task<IReadOnlyList<DeudaPendienteDto>> ObtenerDeudasPendientesAsync(
        int usuarioId,
        int empresaId,
        string tienda,
        int? reg,
        string grupo,
        CancellationToken cancellationToken = default)
    {
        await ValidarAccesoEmpresaAsync(usuarioId, empresaId);

        var items = await _cobranzaRepository.ObtenerDeudasPendientesAsync(
            empresaId, tienda.Trim(), reg, grupo, cancellationToken);

        return items.Select(d => new DeudaPendienteDto(
            d.MovimientoId, d.Fecha, d.FInicio, d.FFinal,
            d.MontoS, d.MontoD, d.Moneda, d.Mes, d.Anno,
            d.Monto, d.Pagado, d.Saldo, d.Concepto, d.Vencida
        )).ToList();
    }

    public async Task<IReadOnlyList<CuotaEstadoDto>> ObtenerCuotasEstadoAsync(
        int usuarioId,
        int empresaId,
        string tienda,
        int? reg,
        string grupo,
        CancellationToken cancellationToken = default)
    {
        await ValidarAccesoEmpresaAsync(usuarioId, empresaId);

        var items = await _cobranzaRepository.ObtenerCuotasEstadoAsync(
            empresaId, tienda.Trim(), reg, grupo, cancellationToken);

        return items.Select(c => new CuotaEstadoDto(
            c.MovimientoId, c.Fecha, c.FInicio, c.FFinal, c.Mes, c.Anno,
            c.Moneda, c.Monto, c.Pagado, c.Saldo, c.Cancelada, c.EsParcial, c.Recibo,
            c.Pagos.Select(p => new CuotaPagoDto(p.Recibo, p.Fecha, p.Monto, p.Usuario)).ToList()
        )).ToList();
    }

    public async Task<MovimientoDto?> ObtenerPorReciboAsync(
        int usuarioId,
        int empresaId,
        string recibo,
        CancellationToken cancellationToken = default)
    {
        await ValidarAccesoEmpresaAsync(usuarioId, empresaId);

        var item = await _cobranzaRepository.ObtenerPorReciboAsync(empresaId, recibo, cancellationToken);
        return item is null ? null : MapToDto(item);
    }

    public async Task<IReadOnlyList<EstadoCuentaLineaDto>> ObtenerEstadoCuentaAsync(
        int usuarioId,
        int empresaId,
        string tienda,
        int reg,
        string grupo,
        CancellationToken cancellationToken = default)
    {
        await ValidarAccesoEmpresaAsync(usuarioId, empresaId);

        var grupoValido = grupo?.ToUpperInvariant().Trim();
        if (grupoValido != "ALQUILER" && grupoValido != "MANTENIMIENTO")
            throw new ArgumentException("El grupo debe ser ALQUILER o MANTENIMIENTO.");

        var items = await _cobranzaRepository.ObtenerEstadoCuentaAsync(
            empresaId, tienda, reg, grupoValido, cancellationToken);

        return items.Select(MapToDto).ToList();
    }

    public async Task<IReadOnlyList<DniTiendaDto>> ObtenerDnisTiendaAsync(
        int usuarioId,
        int empresaId,
        string tienda,
        CancellationToken cancellationToken = default)
    {
        await ValidarAccesoEmpresaAsync(usuarioId, empresaId);

        var (dniPrincipal, nombrePrincipal, otros) =
            await _cobranzaRepository.ObtenerDnisTiendaAsync(empresaId, tienda, cancellationToken);

        var result = new List<DniTiendaDto>();

        if (!string.IsNullOrWhiteSpace(dniPrincipal))
            result.Add(new DniTiendaDto { Dni = dniPrincipal, Nombre = nombrePrincipal, EsPrincipal = true });

        result.AddRange(otros.Select(o => new DniTiendaDto { Dni = o.Dni, Nombre = o.Nombre, EsPrincipal = false }));

        return result;
    }

    public async Task<IReadOnlyList<EstadoCuentaLineaDto>> ObtenerEstadoCuentaPorDniAsync(
        int usuarioId,
        int empresaId,
        string dni,
        string tienda,
        string grupo,
        bool soloTienda,
        bool incluirAnulados,
        CancellationToken cancellationToken = default)
    {
        await ValidarAccesoEmpresaAsync(usuarioId, empresaId);

        var grupoValido = grupo?.ToUpperInvariant().Trim();
        if (grupoValido != "ALQUILER" && grupoValido != "MANTENIMIENTO")
            throw new ArgumentException("El grupo debe ser ALQUILER o MANTENIMIENTO.");

        var items = await _cobranzaRepository.ObtenerEstadoCuentaPorDniAsync(
            empresaId, dni, tienda, grupoValido, soloTienda, incluirAnulados, cancellationToken);

        return items.Select(MapToDto).ToList();
    }

    public async Task<SobreDto> ObtenerSobreAsync(
        int usuarioId,
        int empresaId,
        string tienda,
        int reg,
        bool incluirAnulados,
        CancellationToken cancellationToken = default)
    {
        await ValidarAccesoEmpresaAsync(usuarioId, empresaId);

        if (string.IsNullOrWhiteSpace(tienda))
            throw new ArgumentException("La tienda es obligatoria.");

        var data = await _cobranzaRepository.ObtenerSobreAsync(
            empresaId, tienda, reg, incluirAnulados, cancellationToken);

        return new SobreDto
        {
            Dni                = data.Dni,
            Ruc                = data.Ruc,
            RepresentanteLegal = data.RepresentanteLegal,
            FechaInicio        = data.FechaInicio,
            FechaFin           = data.FechaFin,
            Moneda             = data.Moneda,
            PagoMensual        = data.PagoMensual,
            NumeroMeses        = data.NumeroMeses,
            Cobros             = data.Cobros.Select(MapToDto).ToList(),
        };
    }

    public async Task<IReadOnlyList<HistorialCobranzaItemDto>> ObtenerHistorialAsync(
        int usuarioId,
        int empresaId,
        string? tienda,
        string? piso,
        string? busqueda,
        string? grupo,
        DateTime? fechaDesde,
        DateTime? fechaHasta,
        string? tipoOp = "I",
        string? usuario = null,
        bool incluirAnulados = false,
        string? control = null,
        CancellationToken cancellationToken = default)
    {
        await ValidarAccesoEmpresaAsync(usuarioId, empresaId);
        var items = await _cobranzaRepository.ObtenerHistorialAsync(
            empresaId, tienda, piso, busqueda, grupo, fechaDesde, fechaHasta, tipoOp, usuario,
            incluirAnulados, control, cancellationToken);
        return items.Select(i => new HistorialCobranzaItemDto
        {
            MovimientoId = i.MovimientoId,
            Recibo       = i.Recibo,
            Fecha        = i.Fecha,
            Tienda       = i.Tienda,
            Inquilino    = i.Inquilino,
            Dni          = i.Dni,
            Concepto     = i.Concepto,
            Grupo        = i.Grupo,
            Monto        = i.Monto,
            Moneda       = i.Moneda,
            Piso         = i.Piso,
            Usuario      = i.Usuario,
            Estado       = i.Estado,
            Reg          = i.Reg,
            FechaCon     = i.FechaCon,
            HoraCon      = i.HoraCon,
            TipoCambio   = i.TipoCambio,
            Soles        = i.Soles,
            Neg          = i.Neg,
            IngresoSoles   = i.IngresoSoles,
            IngresoDolares = i.IngresoDolares,
            DolaresEnSoles = i.DolaresEnSoles,
        }).ToList();
    }

    public async Task<int> MarcarControlAsync(
        int usuarioId,
        int empresaId,
        IReadOnlyList<int> movimientoIds,
        bool marcar,
        CancellationToken cancellationToken = default)
    {
        await ValidarAccesoEmpresaAsync(usuarioId, empresaId);
        var ids = movimientoIds.Where(id => id > 0).Distinct().ToList();
        if (ids.Count == 0)
            throw new ArgumentException("Seleccione al menos un recibo.");
        if (ids.Count > 1000)
            throw new ArgumentException("Se pueden marcar hasta 1000 recibos a la vez.");
        return await _cobranzaRepository.MarcarControlAsync(empresaId, ids, marcar, cancellationToken);
    }

    public async Task<IReadOnlyList<DeudorDto>> ObtenerDeudoresAsync(
        int usuarioId,
        int empresaId,
        string grupo,
        bool incluirPorVencer,
        CancellationToken cancellationToken = default)
    {
        await ValidarAccesoEmpresaAsync(usuarioId, empresaId);
        var items = await _cobranzaRepository.ObtenerDeudoresAsync(
            empresaId, grupo, incluirPorVencer, cancellationToken);
        return items.Select(i => new DeudorDto
        {
            Puesto  = i.Puesto,
            Piso    = i.Piso,
            Nombre  = i.Nombre,
            Soles   = i.Soles,
            Dolares = i.Dolares,
        }).ToList();
    }

    public async Task<AnulacionResultDto> AnularReciboAsync(
        int usuarioId,
        int empresaId,
        string recibo,
        string usuario,
        string? motivo,
        CancellationToken cancellationToken = default,
        bool esAdministrador = false)
    {
        await ValidarAccesoEmpresaAsync(usuarioId, empresaId);

        if (string.IsNullOrWhiteSpace(recibo))
            throw new ArgumentException("El número de recibo es obligatorio.");

        var motivoLimpio = ReglasAnulacionRecibo.NormalizarMotivo(motivo);

        // Un recibo de un día con la caja cerrada: solo la administración y con motivo (el mismo de la anulación).
        var fechaRecibo = await _caja.FechaDeReciboAsync(empresaId, recibo.Trim(), cancellationToken);
        var motivoCaja = fechaRecibo is { } fr
            ? await _caja.VerificarAsync(empresaId, fr, esAdministrador, motivoLimpio, "anular un recibo", cancellationToken)
            : null;

        var anulado = await _cobranzaRepository.AnularReciboAsync(
            empresaId, usuarioId, recibo.Trim(), usuario, motivoLimpio, cancellationToken);
        var mov = anulado.Recibo;
        if (motivoCaja is not null && fechaRecibo is { } fra)
            await _caja.RegistrarReaperturaAsync(empresaId, fra, "ANULACION", mov.Recibo ?? recibo, motivoCaja, usuarioId, usuario, cancellationToken);

        var cuotas = anulado.CuotasReabiertas > 0
            ? $" {anulado.CuotasReabiertas} cuota(s) vuelven a quedar pendientes."
            : string.Empty;

        return new AnulacionResultDto
        {
            Recibo  = mov.Recibo ?? recibo,
            Tienda  = mov.Codigo ?? string.Empty,
            Grupo   = mov.Grupo,
            Monto   = mov.MontoD ?? mov.MontoS,
            Moneda  = mov.Moneda,
            Mensaje = $"Recibo '{mov.Recibo}' anulado correctamente.{cuotas}",
            CuotasReabiertas = anulado.CuotasReabiertas,
            Motivo  = motivoLimpio,
        };
    }

    public async Task<ResumenAnulacionReciboDto?> ObtenerResumenAnulacionReciboAsync(
        int usuarioId,
        int empresaId,
        string recibo,
        CancellationToken cancellationToken = default)
    {
        await ValidarAccesoEmpresaAsync(usuarioId, empresaId);

        if (string.IsNullOrWhiteSpace(recibo))
            throw new ArgumentException("El número de recibo es obligatorio.");

        var resumen = await _cobranzaRepository.ObtenerResumenAnulacionReciboAsync(empresaId, recibo.Trim(), cancellationToken);
        if (resumen is null)
            return null;

        var hoy = HoraPeru.Hoy();
        var evaluacion = ReglasAnulacionRecibo.Evaluar(resumen, hoy);
        return new ResumenAnulacionReciboDto
        {
            Recibo = resumen.Recibo,
            Op = resumen.Op,
            Tienda = resumen.Tienda,
            Reg = resumen.Reg,
            Grupo = resumen.Grupo,
            Inquilino = resumen.Inquilino,
            Fecha = resumen.Fecha,
            Monto = resumen.Monto,
            Moneda = resumen.Moneda,
            Cajero = resumen.Cajero,
            OtroDia = resumen.Fecha is { } f && f.Date != hoy.Date,
            PuedeAnular = evaluacion.PuedeAnular,
            Impedimentos = evaluacion.Impedimentos,
            Efectos = evaluacion.Efectos,
            Cuotas = resumen.Cuotas
                .Select(c => new CuotaDeReciboDto(
                    c.CuotaId, c.Mes, c.Anno, ReglasAnulacionRecibo.EtiquetaPeriodo(c.Mes, c.Anno), c.Moneda, c.Importe, c.Aplicado, c.OtrosPagos))
                .ToList(),
        };
    }

    public async Task<IReadOnlyList<ReciboAnuladoContratoDto>> ObtenerRecibosAnuladosDeContratoAsync(
        int usuarioId,
        int empresaId,
        string tienda,
        int? reg,
        CancellationToken cancellationToken = default)
    {
        await ValidarAccesoEmpresaAsync(usuarioId, empresaId);

        if (string.IsNullOrWhiteSpace(tienda))
            throw new ArgumentException("La tienda es obligatoria.");

        var anulados = await _cobranzaRepository.ObtenerRecibosAnuladosDeContratoAsync(empresaId, tienda.Trim(), reg, cancellationToken);
        return anulados.Select(a => new ReciboAnuladoContratoDto
        {
            MovimientoId = a.MovimientoId,
            Recibo = a.Recibo,
            Op = a.Op,
            Grupo = a.Grupo,
            Concepto = a.Concepto,
            Reg = a.Reg,
            Fecha = a.Fecha,
            FechaAnulacion = a.FechaAnulacion,
            AnuladoEl = a.AnuladoEl,
            AnuladoPor = a.AnuladoPor,
            Motivo = a.Motivo,
            Moneda = a.Moneda,
            Monto = a.Monto,
            Soles = a.Soles,
            Cajero = a.Cajero,
            Periodo = a.Periodo,
            CuotasReabiertas = a.CuotasReabiertas,
        }).ToList();
    }

    public async Task<IReadOnlyList<ReciboImpresionDto>> BuscarReciboImpresionAsync(
        int usuarioId,
        int empresaId,
        string numero,
        CancellationToken cancellationToken = default)
    {
        await ValidarAccesoEmpresaAsync(usuarioId, empresaId);

        if (string.IsNullOrWhiteSpace(numero))
            throw new ArgumentException("Escriba el número de recibo.");

        var recibos = await _cobranzaRepository.BuscarReciboImpresionAsync(empresaId, numero.Trim(), cancellationToken);
        return recibos.Select(r => new ReciboImpresionDto
        {
            MovimientoId   = r.MovimientoId,
            Numero         = r.Recibo,
            // La fecha del recibo con la hora en que se grabó: el recibo impreso muestra las dos.
            Fecha          = r.Fecha is null
                ? r.FechaHora
                : r.Fecha.Value.Date + (r.FechaHora?.TimeOfDay ?? TimeSpan.Zero),
            Hora           = r.FechaHora?.ToString("HH:mm:ss"),
            Tienda         = r.Tienda,
            Piso           = r.Piso,
            Inquilino      = r.Inquilino,
            Dni            = r.Dni,
            Ruc            = r.Ruc,
            RepLegal       = r.RepLegal,
            Grupo          = r.Grupo,
            Monto          = r.Monto,
            Moneda         = r.Moneda,
            TipoCambio     = r.TipoCambio,
            Soles          = r.Soles,
            Obs            = r.Obs,
            Reg            = r.Reg,
            FInicio        = r.FInicio,
            FFinal         = r.FFinal,
            NMeses         = r.NMeses,
            PagoMensual    = r.PagoMensual,
            Usuario        = r.Usuario,
            Anulado        = r.Anulado,
            FechaAnulacion = r.FechaAnulacion,
            Periodo        = r.Periodo,
            LecturaHasta   = r.LecturaHasta,
            FechaPago      = r.FechaPago,
            Nota           = r.Nota,
            SaldoQueda     = r.SaldoQueda,
            Cancelado      = r.SaldoQueda is null ? null : r.SaldoQueda <= 0.005m,
            Detalle        = r.Detalle.Select(x => new ReciboImpresionLineaDto(x.Mes, x.Anno, x.Concepto, x.Monto)).ToList(),
        }).ToList();
    }

    // ── Private ───────────────────────────────────────────────────────────────

    private async Task ValidarAccesoEmpresaAsync(int usuarioId, int empresaId)
    {
        var tieneAcceso = await _empresaRepository.UsuarioTieneAccesoAsync(usuarioId, empresaId);
        if (!tieneAcceso)
            throw new UnauthorizedAccessException("Usuario sin acceso a la galeria seleccionada.");
    }

    private static MovimientoDto MapToDto(Movimiento m) => new()
    {
        Id           = m.MovimientoId,
        Recibo       = m.Recibo,
        Fecha        = m.Fecha,
        Op           = m.Op,
        Concepto     = m.Concepto,
        Grupo        = m.Grupo,
        MontoS       = m.MontoS,
        MontoD       = m.MontoD,
        Moneda       = m.Moneda,
        TC           = m.TC,
        Afiliado     = m.Afiliado,
        Codigo       = m.Codigo,
        Piso         = m.Piso,
        DNI          = m.DNI,
        Reg          = m.Reg,
        Obs          = m.Obs,
        Estado       = m.Estado,
        Usuario      = m.Usuario,
        FechaCreacion = m.FechaCreacion,
    };

    private static EstadoCuentaLineaDto MapToDto(EstadoCuentaLinea l) => new()
    {
        Op       = l.Op,
        Tienda   = l.Tienda,
        Recibo   = l.Recibo,
        Fecha    = l.Fecha,
        Concepto = l.Concepto,
        Mes      = l.Mes,
        Anno     = l.Anno,
        Monto    = l.Monto,
        Moneda   = l.Moneda,
        Piso     = l.Piso,
        FInicio  = l.FInicio,
        FFinal   = l.FFinal,
        Anulado  = l.Anulado,
    };
}
