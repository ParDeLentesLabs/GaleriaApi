using GaleriaApi.Application.Dtos;
using GaleriaApi.Application.Interfaces;
using GaleriaApi.Domain.Entities;
using GaleriaApi.Domain.Interfaces.Repositories;
using GaleriaApi.Domain.Services;
using GaleriaApi.Domain.Interfaces.Repositories.Auth;
using Microsoft.Extensions.Logging;

namespace GaleriaApi.Application.Services;

public sealed class PadronService : IPadronService
{
    private readonly IPadronRepository _padronRepository;
    private readonly IEmpresaRepository _empresaRepository;
    private readonly ILocalComercialRepository _localComercialRepository;
    private readonly IDeudaRepository _deudaRepository;
    private readonly IInquilinoRepository _inquilinoRepository;
    private readonly IContratoDocumentoService _contratoDocumentos;
    private readonly ILogger<PadronService> _logger;

    public PadronService(
        IPadronRepository padronRepository,
        IEmpresaRepository empresaRepository,
        ILocalComercialRepository localComercialRepository,
        IDeudaRepository deudaRepository,
        IInquilinoRepository inquilinoRepository,
        IContratoDocumentoService contratoDocumentos,
        ILogger<PadronService> logger)
    {
        _padronRepository = padronRepository;
        _empresaRepository = empresaRepository;
        _localComercialRepository = localComercialRepository;
        _deudaRepository = deudaRepository;
        _inquilinoRepository = inquilinoRepository;
        _contratoDocumentos = contratoDocumentos;
        _logger = logger;
    }

    public async Task<IReadOnlyList<PadronDto>> ListarPorEmpresaAsync(int usuarioId, int empresaId, CancellationToken cancellationToken = default)
    {
        await ValidarAccesoEmpresaAsync(usuarioId, empresaId);
        var items = await _padronRepository.ListarPorEmpresaAsync(empresaId, cancellationToken);
        return items.Select(MapToDto).ToList();
    }

    public async Task<PadronPagedResponseDto> ListarPaginadoPorEmpresaAsync(
        int usuarioId,
        int empresaId,
        string? busqueda,
        string? piso,
        bool incluirInactivas,
        string? situacion,
        string? orderMode,
        int page,
        int pageSize,
        CancellationToken cancellationToken = default)
    {
        await ValidarAccesoEmpresaAsync(usuarioId, empresaId);

        var (items, totalCount, pisos, conteosSituacion) = await _padronRepository.ListarPaginadoPorEmpresaAsync(
            empresaId,
            busqueda,
            piso,
            incluirInactivas,
            situacion,
            orderMode,
            page,
            pageSize,
            cancellationToken);

        var totalPages = pageSize <= 0 ? 0 : (int)Math.Ceiling(totalCount / (double)pageSize);

        // Cuántos archivos del contrato firmado tiene cada fila, para la marca «Firmado» de la lista de contratos.
        var dtos = items.Select(MapToDto).ToList();
        try
        {
            var firmados = await _contratoDocumentos.ContarFirmadosAsync(empresaId, dtos.Select(d => d.Id).ToList(), cancellationToken);
            foreach (var d in dtos)
                d.ContratoFirmados = firmados.TryGetValue(d.Id, out var n) ? n : 0;
        }
        catch (Exception ex)
        {
            // La marca es una ayuda: si falla, la lista sale igual (sin ella).
            _logger.LogError(ex, "No se pudo contar los contratos firmados de la lista.");
        }

        return new PadronPagedResponseDto
        {
            Items = dtos,
            TotalCount = totalCount,
            Page = page < 1 ? 1 : page,
            PageSize = pageSize < 1 ? 25 : pageSize,
            TotalPages = totalPages,
            Pisos = pisos,
            ConteosSituacion = conteosSituacion
        };
    }

    public async Task<PadronDto?> ObtenerPendienteAsync(int usuarioId, int empresaId, string puesto, string dni, CancellationToken cancellationToken = default)
    {
        await ValidarAccesoEmpresaAsync(usuarioId, empresaId);
        var item = await _padronRepository.ObtenerPendienteAsync(empresaId, puesto, dni, cancellationToken);
        return item is null ? null : MapToDto(item);
    }

    public async Task<AltaContratoDto> CrearAsync(int usuarioId, int empresaId, PadronSaveDto dto, CancellationToken cancellationToken = default)
    {
        await ValidarAccesoEmpresaAsync(usuarioId, empresaId);
        var alta = await _padronRepository.CrearAsync(empresaId, await MapToModelAsync(empresaId, dto, cancellationToken), cancellationToken);
        await FijarPlantillaAsync(empresaId, alta.PadronId, "ALTA", cancellationToken);
        return new AltaContratoDto
        {
            Id               = alta.PadronId,
            Situacion        = alta.Situacion,
            PadronAnteriorId = alta.PadronAnteriorId,
            RegAnterior      = alta.RegAnterior,
            FinAnterior      = alta.FinAnterior,
            AnteriorCerrado  = alta.AnteriorCerrado,
            FechaInicio      = alta.FechaInicio,
        };
    }

    public async Task<bool> ActualizarAsync(int usuarioId, int empresaId, int padronId, PadronSaveDto dto, CancellationToken cancellationToken = default)
    {
        await ValidarAccesoEmpresaAsync(usuarioId, empresaId);
        return await _padronRepository.ActualizarAsync(empresaId, padronId, await MapToModelAsync(empresaId, dto, cancellationToken), cancellationToken);
    }

    public async Task<bool> SincronizarPagoMensualAsync(int usuarioId, int empresaId, int tiendaId, decimal? pagoMensual, string? moneda, CancellationToken cancellationToken = default)
    {
        await ValidarAccesoEmpresaAsync(usuarioId, empresaId);
        ValidarPagoMensual(pagoMensual);
        return await _padronRepository.ActualizarPagoMensualPorTiendaIdAsync(empresaId, tiendaId, pagoMensual, moneda, cancellationToken);
    }

    public async Task<AnulacionContratoDto?> ResumenAnulacionAsync(int usuarioId, int empresaId, int padronId, CancellationToken cancellationToken = default)
    {
        await ValidarAccesoEmpresaAsync(usuarioId, empresaId);
        var resumen = await _padronRepository.ObtenerResumenAnulacionAsync(empresaId, padronId, cancellationToken);
        return resumen is null ? null : AnulacionContratoDto.Desde(resumen, ReglasAnulacionContrato.Evaluar(resumen));
    }

    public async Task<AnulacionRealizada?> AnularAsync(
        int usuarioId, int empresaId, int padronId, string motivo, string? usuario, CancellationToken cancellationToken = default)
    {
        await ValidarAccesoEmpresaAsync(usuarioId, empresaId);

        var limpio = (motivo ?? string.Empty).Trim();
        if (limpio.Length < ReglasAnulacionContrato.MotivoMinimo)
        {
            throw new ArgumentException($"Escriba el motivo de la anulación (al menos {ReglasAnulacionContrato.MotivoMinimo} caracteres): queda registrado.");
        }

        if (limpio.Length > ReglasAnulacionContrato.MotivoMaximo)
        {
            throw new ArgumentException($"El motivo es muy largo (como máximo {ReglasAnulacionContrato.MotivoMaximo} caracteres).");
        }

        return await _padronRepository.AnularAsync(empresaId, padronId, limpio, usuario, cancellationToken);
    }

    public async Task<RenovacionResultadoDto?> RenovarAsync(
        int usuarioId, int empresaId, int padronId, RenovarContratoDto? dto, string? usuario,
        CancellationToken cancellationToken = default)
    {
        await ValidarAccesoEmpresaAsync(usuarioId, empresaId);

        var renovacion = await _padronRepository.RenovarAsync(
            empresaId,
            padronId,
            new RenovacionSolicitud(dto?.NumeroMeses, dto?.PagoMensual, dto?.Moneda, dto?.FechaInicio, usuario),
            cancellationToken);
        if (renovacion is null)
        {
            return null;
        }

        var contrato = renovacion.Nuevo;
        await FijarPlantillaAsync(empresaId, contrato.PadronId, "RENOVACION", cancellationToken);

        // Renovar solo creaba el contrato: el inquilino quedaba con el plazo ampliado pero
        // sin deuda, asi que en Cobranzas no habia nada que cobrarle. Se generan las cuotas
        // del periodo nuevo, una por mes, que se pueden cobrar enteras o en partes.
        var cuotas = ConstruirCuotasDelContrato(empresaId, contrato);
        var generadas = 0;
        string? avisoCuotas = null;
        if (cuotas.Count > 0)
        {
            try
            {
                var (insertadas, _, _) = await _deudaRepository.GenerarLoteAsync(empresaId, cuotas, cancellationToken);
                generadas = insertadas;
            }
            catch (Exception ex)
            {
                // El contrato ya quedo creado: devolver un error aqui lo haria invisible y el
                // usuario renovaria otra vez, duplicandolo. Se avisa y se puede reintentar
                // desde Deuda de Alquiler, que omite las cuotas ya existentes. El detalle va al
                // registro, no al usuario (F-06).
                _logger.LogError(ex, "No se generaron las cuotas de la renovación del contrato {PadronId}.", contrato.PadronId);
                avisoCuotas = "El contrato se renovó, pero no se pudieron generar las cuotas. Genérelas desde Deuda de Alquiler (se omiten las que ya existan).";
            }
        }

        return new RenovacionResultadoDto
        {
            PadronId        = contrato.PadronId,
            Reg             = contrato.Reg,
            Tienda          = contrato.Puesto,
            PadronAnteriorId = renovacion.PadronAnteriorId,
            RegAnterior     = renovacion.RegAnterior,
            FechaInicio     = contrato.FechaInicio,
            FechaFin        = contrato.FechaFin,
            NumeroMeses     = contrato.NumeroMeses,
            PagoMensual     = contrato.PagoMensual,
            Moneda          = contrato.Moneda,
            CuotasGeneradas = generadas,
            TotalGenerado   = generadas * contrato.PagoMensual,
            Aviso           = avisoCuotas,
            Situacion       = renovacion.SituacionNueva,
            AnteriorCerrado = renovacion.AnteriorCerrado,
        };
    }

    /// <summary>
    /// El contrato nuevo queda con la versión de la plantilla que rige hoy: si la plantilla cambia después, se sigue
    /// imprimiendo con la suya. Si esto falla, el contrato ya está creado y no se deshace: la versión se le fija la primera
    /// vez que se imprima.
    /// </summary>
    private async Task FijarPlantillaAsync(int empresaId, int padronId, string origen, CancellationToken cancellationToken)
    {
        try
        {
            await _contratoDocumentos.FijarPlantillaAsync(empresaId, padronId, origen, cancellationToken);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "No se fijó la versión de la plantilla del contrato {PadronId}.", padronId);
        }
    }

    /// <summary>
    /// Amplía el plazo del mismo contrato con una adenda y genera las cuotas de los meses agregados, con la misma
    /// regla que el alta y la renovación. Si las cuotas fallan, la ampliación queda y se avisa: se pueden generar
    /// después desde Deuda de Alquiler, que omite las existentes.
    /// </summary>
    public async Task<AmpliacionResultadoDto?> AmpliarAsync(
        int usuarioId, int empresaId, int padronId, AmpliarContratoDto dto, string? usuario,
        CancellationToken cancellationToken = default)
    {
        await ValidarAccesoEmpresaAsync(usuarioId, empresaId);

        var ampliacion = await _padronRepository.AmpliarAsync(
            empresaId, padronId,
            new AmpliacionSolicitud(dto.MesesAgregados, dto.PagoMensual, dto.Observacion, usuario),
            cancellationToken);
        if (ampliacion is null)
        {
            return null;
        }

        var periodo = ampliacion.Periodo;
        var cuotas = ConstruirCuotasDelContrato(empresaId, periodo);
        int generadas = 0, omitidas = 0;
        string? aviso = null;
        try
        {
            var (insertadas, yaExistian, _) = await _deudaRepository.GenerarLoteAsync(empresaId, cuotas, cancellationToken);
            generadas = insertadas;
            omitidas = yaExistian;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "No se generaron las cuotas de la adenda {AmpliacionId} del contrato {PadronId}.",
                ampliacion.AmpliacionId, periodo.PadronId);
            aviso = "El contrato se amplió, pero no se pudieron generar las cuotas. Genérelas desde Deuda de Alquiler (se omiten las que ya existan).";
        }

        return new AmpliacionResultadoDto
        {
            AmpliacionId     = ampliacion.AmpliacionId,
            Numero           = ampliacion.Numero,
            PadronId         = periodo.PadronId,
            Reg              = periodo.Reg,
            Tienda           = periodo.Puesto,
            FechaFinAnterior = ampliacion.FinAnterior,
            FechaFinNueva    = ampliacion.FinNuevo,
            MesesAgregados   = periodo.NumeroMeses,
            NumeroMesesTotal = ampliacion.MesesTotal,
            PagoMensual      = periodo.PagoMensual,
            Moneda           = periodo.Moneda,
            CuotasGeneradas  = generadas,
            TotalGenerado    = generadas * periodo.PagoMensual,
            CuotasOmitidas   = omitidas,
            Aviso            = aviso,
        };
    }

    public async Task<ContratoVigenteDeTiendaDto?> ObtenerVigenteDeTiendaAsync(
        int usuarioId, int empresaId, string puesto, CancellationToken cancellationToken = default)
    {
        await ValidarAccesoEmpresaAsync(usuarioId, empresaId);
        var c = await _padronRepository.ObtenerVigenteDeTiendaAsync(empresaId, puesto, cancellationToken);
        return c is null ? null : new ContratoVigenteDeTiendaDto
        {
            PadronId    = c.PadronId,
            Reg         = c.Reg,
            Nombre      = c.Nombre,
            Situacion   = c.Situacion,
            FechaInicio = c.FechaInicio,
            FechaFin    = c.FechaFin,
            InicioSiguiente = c.InicioSiguiente,
        };
    }

    public async Task<IReadOnlyList<AmpliacionDto>> ListarAmpliacionesAsync(
        int usuarioId, int empresaId, int padronId, CancellationToken cancellationToken = default)
    {
        await ValidarAccesoEmpresaAsync(usuarioId, empresaId);
        var lista = await _padronRepository.ListarAmpliacionesAsync(empresaId, padronId, null, cancellationToken);
        return lista.Select(a => new AmpliacionDto
        {
            AmpliacionId     = a.AmpliacionId,
            Numero           = a.Numero,
            PadronId         = a.PadronId,
            Reg              = a.Reg,
            Tienda           = a.Tienda,
            FechaFinAnterior = a.FechaFinAnterior,
            FechaFinNueva    = a.FechaFinNueva,
            MesesAnteriores  = a.MesesAnteriores,
            MesesAgregados   = a.MesesAgregados,
            PagoMensual      = a.PagoMensual,
            Moneda           = a.Moneda,
            Observacion      = a.Observacion,
            Usuario          = a.Usuario,
            FechaRegistro    = DateTime.SpecifyKind(a.FechaRegistroUtc, DateTimeKind.Utc),
        }).ToList();
    }

    /// <summary>
    /// Genera la deuda de alquiler de un contrato. El alta no la genera sola: al crear
    /// el contrato se pregunta, y esto es lo que responde ese "si". Es la misma regla
    /// que usa la renovacion, asi que las cuotas salen identicas por los dos caminos.
    /// </summary>
    public async Task<GeneracionCuotasResultadoDto?> GenerarCuotasAsync(
        int usuarioId, int empresaId, int padronId, CancellationToken cancellationToken = default)
    {
        await ValidarAccesoEmpresaAsync(usuarioId, empresaId);

        var contrato = await _padronRepository.ObtenerContratoAsync(empresaId, padronId, cancellationToken);
        if (contrato is null)
        {
            return null;
        }

        var cuotas = ConstruirCuotasDelContrato(empresaId, contrato);
        if (cuotas.Count == 0)
        {
            return new GeneracionCuotasResultadoDto
            {
                PadronId    = contrato.PadronId,
                Puesto      = contrato.Puesto,
                Reg         = contrato.Reg,
                PagoMensual = contrato.PagoMensual,
                Moneda      = contrato.Moneda,
                NumeroMeses = contrato.NumeroMeses,
                Mensaje     = "El contrato no tiene plazo o pago mensual, asi que no hay cuotas que generar.",
            };
        }

        var (insertadas, omitidas, fueraDeContrato) =
            await _deudaRepository.GenerarLoteAsync(empresaId, cuotas, cancellationToken);

        var partes = new List<string> { $"Se generaron {insertadas} cuota(s) de alquiler." };
        if (omitidas > 0)        partes.Add($"Se omitieron {omitidas} porque ya existia la cuota de ese mes.");
        if (fueraDeContrato > 0) partes.Add($"Se descartaron {fueraDeContrato} por caer fuera del periodo del contrato.");

        return new GeneracionCuotasResultadoDto
        {
            PadronId        = contrato.PadronId,
            Puesto          = contrato.Puesto,
            Reg             = contrato.Reg,
            PagoMensual     = contrato.PagoMensual,
            Moneda          = contrato.Moneda,
            NumeroMeses     = contrato.NumeroMeses,
            Insertadas      = insertadas,
            Omitidas        = omitidas,
            FueraDeContrato = fueraDeContrato,
            TotalGenerado   = insertadas * contrato.PagoMensual,
            Mensaje         = string.Join(" ", partes),
        };
    }

    /// <summary>Las cuotas del plazo renovado, con la regla de contrato de Domain.</summary>
    private static List<DeudaLinea> ConstruirCuotasDelContrato(int empresaId, RenovacionContrato c) =>
        CuotasDelContrato.Construir(c.FechaInicio, c.NumeroMeses, c.PagoMensual)
            .Select(q => new DeudaLinea
            {
                EmpresaId        = empresaId,
                Tienda           = c.Puesto,
                Reg              = c.Reg,
                Piso             = c.Piso,
                FechaVencimiento = q.Desde,
                Desde            = q.Desde,
                Hasta            = q.Hasta,
                Importe          = q.Importe,
                Mes              = q.Mes.ToString("00"),
                Anno             = q.Anno,
                Moneda           = c.Moneda,
            })
            .ToList();

    public async Task<IReadOnlyList<PadronGestionItemDto>> ListarParaGestionAsync(int usuarioId, int empresaId, CancellationToken cancellationToken = default)
    {
        await ValidarAccesoEmpresaAsync(usuarioId, empresaId);
        var items = await _padronRepository.ListarParaGestionAsync(empresaId, cancellationToken);
        return items.Select(x => new PadronGestionItemDto
        {
            PadronId = x.PadronId,
            Puesto = x.Puesto,
            Nombre = x.Nombre,
            Situacion = x.Situacion,
            PisoNombre = x.PisoNombre,
            PisoOrden = x.PisoOrden
        }).ToList();
    }

    public async Task<bool> ActualizarSituacionAsync(int usuarioId, int empresaId, int padronId, string situacion, CancellationToken cancellationToken = default)
    {
        await ValidarAccesoEmpresaAsync(usuarioId, empresaId);
        // FUTURO no se pone a mano: lo da el alta o la renovación de un contrato que empieza después de hoy.
        if (!new[] { "ACTUAL", "LIBRE", "VENCIDO" }.Contains(situacion, StringComparer.OrdinalIgnoreCase))
        {
            throw new ArgumentException("Situacion inválida. Valores permitidos: ACTUAL, LIBRE, VENCIDO.");
        }

        return await _padronRepository.ActualizarSituacionAsync(empresaId, padronId, situacion.ToUpperInvariant(), cancellationToken);
    }

    /// <summary>Un pago mensual de −1, 0 o 0,001 se guardaba tal cual (B-07 del CODIGO 123); vacío lo deja sin pago.</summary>
    private static void ValidarPagoMensual(decimal? pagoMensual)
    {
        if (pagoMensual is not { } pago)
        {
            return;
        }

        ReglasDeDatos.Exigir(
            ReglasDeDatos.MotivoMonto(pago, "El pago mensual"),
            pago > 999_999.99m ? "El pago mensual no puede pasar de 999 999,99." : null);
    }

    private async Task ValidarAccesoEmpresaAsync(int usuarioId, int empresaId)
    {
        var tieneAcceso = await _empresaRepository.UsuarioTieneAccesoAsync(usuarioId, empresaId);
        if (!tieneAcceso)
        {
            throw new UnauthorizedAccessException("Usuario sin acceso a la galeria seleccionada.");
        }
    }

    private static PadronDto MapToDto(Padron item)
    {
        return new PadronDto
        {
            Id = item.PadronId,
            EmpresaId = item.EmpresaId,
            Puesto = item.Puesto,
            Reg = item.Reg,
            PisoId = item.PisoId,
            Piso = item.PisoNombre,
            PisoTexto = item.PisoTexto,
            Nombre = item.Nombre,
            Situacion = item.Situacion,
            Ruc = item.Ruc,
            Dni = item.Dni,
            RepresentanteLegal = item.RepresentanteLegal,
            Telefono = item.Telefono,
            Celular = item.Celular,
            Fax = item.Fax,
            Direccion = item.Direccion,
            NumeroPartida = item.NumeroPartida,
            NumeroCarnet = item.NumeroCarnet,
            Observaciones = item.Observaciones,
            Metraje = item.Metraje,
            PagoMensual = item.PagoMensual,
            FechaInicio = item.FechaInicio,
            FechaFin = item.FechaFin,
            NumeroMeses = item.NumeroMeses,
            Orden = item.Orden,
            Moneda = item.Moneda,
            Libre = item.Libre,
            TiendaId = item.TiendaId,
            InquilinoId = item.InquilinoId,
            Version = item.Version,
            CancelaAlquiler = item.CancelaAlquiler,
            CancelaMantenimiento = item.CancelaMantenimiento,
            Upe = item.Upe,
            Activo = item.Activo
        };
    }

    private async Task<PadronSaveModel> MapToModelAsync(int empresaId, PadronSaveDto dto, CancellationToken cancellationToken)
    {
        var tiendaId = await ResolveTiendaIdAsync(empresaId, dto, cancellationToken);

        // El nombre del contrato es el de quien alquila: si no se escribe, el del inquilino elegido (el nombre del local no cuenta).
        string? nombreInquilino = null;
        if (string.IsNullOrWhiteSpace(dto.Nombre) && dto.InquilinoId is > 0)
        {
            nombreInquilino = (await _inquilinoRepository.ObtenerPorIdAsync(dto.InquilinoId.Value, empresaId, cancellationToken))?.Nombre;
        }

        var nombre = NombreContrato.Resolver(dto.Nombre, nombreInquilino);

        // Situaciones conocidas. FUTURO no se elige: el alta y la edición lo deciden por la fecha de inicio (un FUTURO
        // pedido sin fecha quedaba así para siempre, B-25). Vacío se conserva en los contratos antiguos que lo tienen.
        var situacion = dto.Situacion?.Trim().ToUpperInvariant();
        if (!string.IsNullOrEmpty(situacion) && situacion is not ("ACTUAL" or ContratoSiguiente.Futuro or "VENCIDO" or "LIBRE"))
        {
            throw new ArgumentException("Situación inválida. Valores permitidos: ACTUAL, VENCIDO o LIBRE (FUTURO lo pone el sistema según la fecha de inicio).");
        }

        // Fechas absurdas (año 1 o 9999) desbordaban el cálculo del fin (B-07) y un plazo cambiado sin las fechas dejaba
        // meses sin cuota y corría el contrato siguiente (B-37). Ningún contrato guardado incumple estas reglas (03/10/2026).
        // Se miran antes de calcular el fin (con un inicio en 9999 el cálculo desbordaba) y otra vez con el fin calculado.
        var motivo = ContratoSiguiente.MotivoFechasInvalidas(dto.FechaInicio, dto.FechaFin, dto.NumeroMeses);

        // Por la API podía llegar el plazo sin la fecha de fin y el contrato quedaba sin fin, lo que rompe el contrato
        // siguiente y la activación (B-26): el fin sale del inicio y el plazo.
        var fechaFin = dto.FechaFin;
        if (motivo is null && fechaFin is null && dto.FechaInicio is { } inicio
            && dto.NumeroMeses is { } meses && meses >= ContratoSiguiente.MesesMinimos && meses <= ContratoSiguiente.MesesMaximos)
        {
            fechaFin = inicio.Date.AddMonths((int)meses);
            motivo = ContratoSiguiente.MotivoFechasInvalidas(dto.FechaInicio, fechaFin, dto.NumeroMeses);
        }

        if (motivo is not null)
        {
            throw new ArgumentException(motivo);
        }

        return new PadronSaveModel
        {
            Puesto = dto.Puesto,
            Reg = dto.Reg,
            PisoId = dto.PisoId,
            PisoTexto = dto.PisoTexto,
            // El nombre del contrato es el de quien alquila (su razón social), no el nombre del local: sin uno escrito sale del inquilino.
            Nombre = nombre,
            Situacion = situacion,
            Ruc = dto.Ruc,
            Dni = dto.Dni,
            RepresentanteLegal = dto.RepresentanteLegal,
            Telefono = dto.Telefono,
            Celular = dto.Celular,
            Direccion = dto.Direccion,
            Email = dto.Email,
            Fax = dto.Fax,
            NumeroPartida = dto.NumeroPartida,
            NumeroCarnet = dto.NumeroCarnet,
            Observaciones = dto.Observaciones,
            Observaciones1 = dto.Observaciones1,
            MontoAlquiler = dto.MontoAlquiler,
            Metraje = dto.Metraje,
            FechaInicio = dto.FechaInicio,
            FechaFin = fechaFin,
            NumeroMeses = dto.NumeroMeses,
            Orden = dto.Orden,
            OrdenPuesto = dto.OrdenPuesto,
            MontoTotal = dto.MontoTotal,
            MontoBase = dto.MontoBase,
            MontoArbitrios = dto.MontoArbitrios,
            PagoMensual = dto.PagoMensual,
            Arbitrio = dto.Arbitrio,
            Varios = dto.Varios,
            Diferencia = dto.Diferencia,
            FechaInicioMes = dto.FechaInicioMes,
            Mes = dto.Mes,
            Anno = dto.Anno,
            Luz = dto.Luz,
            LecturaAnterior = dto.LecturaAnterior,
            LecturaActual = dto.LecturaActual,
            Consumo = dto.Consumo,
            MarcaLuz = dto.MarcaLuz,
            ReciboLuz = dto.ReciboLuz,
            LecturaAnterior1 = dto.LecturaAnterior1,
            LecturaActual1 = dto.LecturaActual1,
            ConsumoAgua = dto.ConsumoAgua,
            CargoFijo = dto.CargoFijo,
            Redondeo = dto.Redondeo,
            TotalFactura = dto.TotalFactura,
            CancelaAlquiler = dto.CancelaAlquiler,
            CancelaMantenimiento = dto.CancelaMantenimiento,
            Marca = dto.Marca,
            Activo = dto.Activo,
            Moneda = dto.Moneda,
            Libre = dto.Libre,
            Upe = dto.Upe,
            TiendaId = tiendaId,
            InquilinoId = dto.InquilinoId,
            Version = dto.Version
        };
    }

    private async Task<int?> ResolveTiendaIdAsync(int empresaId, PadronSaveDto dto, CancellationToken cancellationToken)
    {
        if (dto.TiendaId.HasValue)
        {
            var tiendaSeleccionada = await _localComercialRepository.ObtenerPorIdAsync(dto.TiendaId.Value, cancellationToken);
            if (tiendaSeleccionada is null || tiendaSeleccionada.EmpresaId != empresaId)
            {
                throw new InvalidOperationException("La tienda seleccionada no pertenece a la galeria actual.");
            }

            // El puesto tiene que ser el de la tienda elegida: con otro, la tienda quedaba con dos contratos vigentes
            // que la regla del contrato siguiente (que mira el puesto) no veía (B-24).
            var codigo = tiendaSeleccionada.Codigo?.Trim() ?? string.Empty;
            if (codigo.Length > 0 && !string.Equals(codigo, dto.Puesto?.Trim(), StringComparison.OrdinalIgnoreCase))
            {
                throw new ArgumentException(
                    $"La tienda elegida es la {codigo} y el puesto dice {dto.Puesto?.Trim()}: vuelva a elegir la tienda.");
            }

            return tiendaSeleccionada.TiendaId;
        }

        var puestoNormalizado = dto.Puesto?.Trim();
        if (string.IsNullOrWhiteSpace(puestoNormalizado))
        {
            return null;
        }

        var tiendaPorPuesto = await _localComercialRepository.ObtenerPorCodigoAsync(empresaId, puestoNormalizado, cancellationToken);
        return tiendaPorPuesto?.TiendaId;
    }
}
