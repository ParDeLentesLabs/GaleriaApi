using GaleriaApi.Application.Dtos;
using GaleriaApi.Application.Interfaces;
using GaleriaApi.Domain.Entities;
using GaleriaApi.Domain.Interfaces.Repositories;
using GaleriaApi.Domain.Interfaces.Repositories.Auth;

namespace GaleriaApi.Application.Services;

public sealed class SituacionActualService : ISituacionActualService
{
    private readonly ISituacionActualRepository _situacionRepository;
    private readonly IEmpresaRepository _empresaRepository;

    public SituacionActualService(ISituacionActualRepository situacionRepository, IEmpresaRepository empresaRepository)
    {
        _situacionRepository = situacionRepository;
        _empresaRepository = empresaRepository;
    }

    public async Task<IReadOnlyList<SituacionActualDto>> ListarPorEmpresaAsync(int usuarioId, int empresaId, CancellationToken cancellationToken = default)
    {
        await ValidarAccesoEmpresaAsync(usuarioId, empresaId);
        var items = await _situacionRepository.ListarPorEmpresaAsync(empresaId, cancellationToken);
        return items.Select(MapToDto).ToList();
    }

    public async Task<IReadOnlyList<SituacionActualDto>> ListarPorTiendaAsync(int usuarioId, int empresaId, string tienda, CancellationToken cancellationToken = default)
    {
        await ValidarAccesoEmpresaAsync(usuarioId, empresaId);
        var items = await _situacionRepository.ListarPorTiendaAsync(empresaId, tienda, cancellationToken);
        return items.Select(MapToDto).ToList();
    }

    public async Task<IReadOnlyList<SituacionActualDto>> ListarRelacionPadronAsync(int usuarioId, int empresaId, CancellationToken cancellationToken = default)
    {
        await ValidarAccesoEmpresaAsync(usuarioId, empresaId);
        var items = await _situacionRepository.ListarRelacionPadronAsync(empresaId, cancellationToken);
        return items.Select(MapToDto).ToList();
    }

    public async Task<IReadOnlyList<SituacionActualDto>> ListarPorRegAsync(int usuarioId, int empresaId, int reg, CancellationToken cancellationToken = default)
    {
        await ValidarAccesoEmpresaAsync(usuarioId, empresaId);
        var items = await _situacionRepository.ListarPorRegAsync(empresaId, reg, cancellationToken);
        return items.Select(MapToDto).ToList();
    }

    private async Task ValidarAccesoEmpresaAsync(int usuarioId, int empresaId)
    {
        var tieneAcceso = await _empresaRepository.UsuarioTieneAccesoAsync(usuarioId, empresaId);
        if (!tieneAcceso)
        {
            throw new UnauthorizedAccessException("Usuario sin acceso a la galeria seleccionada.");
        }
    }

    private static SituacionActualDto MapToDto(SituacionActual item)
    {
        return new SituacionActualDto
        {
            Id = item.SituacionActualId,
            EmpresaId = item.EmpresaId,
            Tienda = item.Tienda,
            Reg = item.Reg,
            Nombre = item.Nombre,
            Area = item.Area,
            Situacion = item.Situacion,
            FechaInicio = item.FechaInicio,
            FechaFin = item.FechaFin,
            Meses = item.Meses,
            Mensual = item.Mensual,
            TotalSoles = item.TotalSoles,
            TotalDolares = item.TotalDolares,
            ACuenta = item.ACuenta,
            SaldoSoles = item.SaldoSoles,
            SaldoDolares = item.SaldoDolares,
            R1 = item.R1,
            R2 = item.R2,
            R3 = item.R3,
            R3Soles = item.R3Soles,
            R3Dolares = item.R3Dolares,
            Periodo = item.Periodo,
            Vencimiento = item.Vencimiento,
            Estado = item.Estado,
            CreatedAt = item.CreatedAt,
            Moneda = item.Moneda
        };
    }
}
