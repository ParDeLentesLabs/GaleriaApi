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

    public PadronService(IPadronRepository padronRepository, IEmpresaRepository empresaRepository)
    {
        _padronRepository = padronRepository;
        _empresaRepository = empresaRepository;
    }

    public async Task<IReadOnlyList<PadronDto>> ListarPorEmpresaAsync(int usuarioId, int empresaId, CancellationToken cancellationToken = default)
    {
        await ValidarAccesoEmpresaAsync(usuarioId, empresaId);
        var items = await _padronRepository.ListarPorEmpresaAsync(empresaId, cancellationToken);
        return items.Select(MapToDto).ToList();
    }

    public async Task<int> CrearAsync(int usuarioId, int empresaId, PadronSaveDto dto, CancellationToken cancellationToken = default)
    {
        await ValidarAccesoEmpresaAsync(usuarioId, empresaId);
        return await _padronRepository.CrearAsync(empresaId, MapToModel(dto), cancellationToken);
    }

    public async Task<bool> ActualizarAsync(int usuarioId, int empresaId, int padronId, PadronSaveDto dto, CancellationToken cancellationToken = default)
    {
        await ValidarAccesoEmpresaAsync(usuarioId, empresaId);
        return await _padronRepository.ActualizarAsync(empresaId, padronId, MapToModel(dto), cancellationToken);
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
            CancelaAlquiler = item.CancelaAlquiler,
            CancelaMantenimiento = item.CancelaMantenimiento,
            Upe = item.Upe,
            Activo = item.Activo
        };
    }

    private static PadronSaveModel MapToModel(PadronSaveDto dto)
    {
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
            TiendaId = dto.TiendaId
        };
    }
}
