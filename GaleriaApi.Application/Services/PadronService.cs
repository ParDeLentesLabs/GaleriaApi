using GaleriaApi.Application.Dtos;
using GaleriaApi.Application.Interfaces;
using GaleriaApi.Domain.Entities;
using GaleriaApi.Domain.Interfaces.Repositories;
using GaleriaApi.Domain.Services;
using GaleriaApi.Domain.Interfaces.Repositories.Auth;

namespace GaleriaApi.Application.Services;

public sealed class PadronService : IPadronService
{
    private readonly IPadronRepository _padronRepository;
    private readonly IEmpresaRepository _empresaRepository;
    private readonly ILocalComercialRepository _localComercialRepository;
    private readonly IDeudaRepository _deudaRepository;

    public PadronService(
        IPadronRepository padronRepository,
        IEmpresaRepository empresaRepository,
        ILocalComercialRepository localComercialRepository,
        IDeudaRepository deudaRepository)
    {
        _padronRepository = padronRepository;
        _empresaRepository = empresaRepository;
        _localComercialRepository = localComercialRepository;
        _deudaRepository = deudaRepository;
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

        return new PadronPagedResponseDto
        {
            Items = items.Select(MapToDto).ToList(),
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

    public async Task<int> CrearAsync(int usuarioId, int empresaId, PadronSaveDto dto, CancellationToken cancellationToken = default)
    {
        await ValidarAccesoEmpresaAsync(usuarioId, empresaId);
        return await _padronRepository.CrearAsync(empresaId, await MapToModelAsync(empresaId, dto, cancellationToken), cancellationToken);
    }

    public async Task<bool> ActualizarAsync(int usuarioId, int empresaId, int padronId, PadronSaveDto dto, CancellationToken cancellationToken = default)
    {
        await ValidarAccesoEmpresaAsync(usuarioId, empresaId);
        return await _padronRepository.ActualizarAsync(empresaId, padronId, await MapToModelAsync(empresaId, dto, cancellationToken), cancellationToken);
    }

    public async Task<bool> SincronizarPagoMensualAsync(int usuarioId, int empresaId, int tiendaId, decimal? pagoMensual, string? moneda, CancellationToken cancellationToken = default)
    {
        await ValidarAccesoEmpresaAsync(usuarioId, empresaId);
        return await _padronRepository.ActualizarPagoMensualPorTiendaIdAsync(empresaId, tiendaId, pagoMensual, moneda, cancellationToken);
    }

    public async Task<bool> ActualizarPagoMensualAsync(int usuarioId, int empresaId, int padronId, decimal? pagoMensual, string? moneda, CancellationToken cancellationToken = default)
    {
        await ValidarAccesoEmpresaAsync(usuarioId, empresaId);
        return await _padronRepository.ActualizarPagoMensualPorPadronIdAsync(empresaId, padronId, pagoMensual, moneda, cancellationToken);
    }

    public async Task<bool> EliminarAsync(int usuarioId, int empresaId, int padronId, CancellationToken cancellationToken = default)
    {
        await ValidarAccesoEmpresaAsync(usuarioId, empresaId);
        return await _padronRepository.EliminarAsync(empresaId, padronId, cancellationToken);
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
                // desde Deuda de Alquiler, que omite las cuotas ya existentes.
                avisoCuotas = $"El contrato se renovó, pero no se pudieron generar las cuotas: {ex.Message}";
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
        };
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
        if (!new[] { "ACTUAL", "LIBRE", "VENCIDO" }.Contains(situacion, StringComparer.OrdinalIgnoreCase))
        {
            throw new ArgumentException("Situacion inválida. Valores permitidos: ACTUAL, LIBRE, VENCIDO.");
        }

        return await _padronRepository.ActualizarSituacionAsync(empresaId, padronId, situacion.ToUpperInvariant(), cancellationToken);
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
            CancelaAlquiler = item.CancelaAlquiler,
            CancelaMantenimiento = item.CancelaMantenimiento,
            Upe = item.Upe,
            Activo = item.Activo
        };
    }

    private async Task<PadronSaveModel> MapToModelAsync(int empresaId, PadronSaveDto dto, CancellationToken cancellationToken)
    {
        var tiendaId = await ResolveTiendaIdAsync(empresaId, dto, cancellationToken);

        return new PadronSaveModel
        {
            Puesto = dto.Puesto,
            Reg = dto.Reg,
            PisoId = dto.PisoId,
            PisoTexto = dto.PisoTexto,
            Nombre = dto.Nombre,
            Situacion = dto.Situacion,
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
            FechaFin = dto.FechaFin,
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
            InquilinoId = dto.InquilinoId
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
