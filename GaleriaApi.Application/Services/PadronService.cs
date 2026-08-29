using GaleriaApi.Application.Dtos;
using GaleriaApi.Application.Interfaces;
using GaleriaApi.Domain.Entities;
using GaleriaApi.Domain.Interfaces.Repositories;
using GaleriaApi.Domain.Interfaces.Repositories.Auth;

namespace GaleriaApi.Application.Services;

public sealed class PadronService : IPadronService
{
    private readonly IPadronRepository _padronRepository;
    private readonly IEmpresaRepository _empresaRepository;
    private readonly ILocalComercialRepository _localComercialRepository;

    public PadronService(IPadronRepository padronRepository, IEmpresaRepository empresaRepository, ILocalComercialRepository localComercialRepository)
    {
        _padronRepository = padronRepository;
        _empresaRepository = empresaRepository;
        _localComercialRepository = localComercialRepository;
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

    public async Task<int?> RenovarAsync(int usuarioId, int empresaId, int padronId, CancellationToken cancellationToken = default)
    {
        await ValidarAccesoEmpresaAsync(usuarioId, empresaId);
        return await _padronRepository.RenovarAsync(empresaId, padronId, cancellationToken);
    }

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
        if (tiendaPorPuesto is null)
        {
            throw new InvalidOperationException($"No se encontró una tienda asociada al puesto {puestoNormalizado}.");
        }

        return tiendaPorPuesto.TiendaId;
    }
}
