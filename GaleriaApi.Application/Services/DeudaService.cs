using GaleriaApi.Application.Dtos;
using GaleriaApi.Application.Interfaces;
using GaleriaApi.Domain.Entities;
using GaleriaApi.Domain.Interfaces.Repositories;
using GaleriaApi.Domain.Interfaces.Repositories.Auth;

namespace GaleriaApi.Application.Services;

public sealed class DeudaService : IDeudaService
{
    private readonly IDeudaRepository _deudaRepository;
    private readonly IEmpresaRepository _empresaRepository;

    public DeudaService(IDeudaRepository deudaRepository, IEmpresaRepository empresaRepository)
    {
        _deudaRepository = deudaRepository;
        _empresaRepository = empresaRepository;
    }

    public async Task<int> GenerarDeudasAlquilerAsync(int usuarioId, int empresaId, GenerarDeudasDto dto, CancellationToken cancellationToken = default)
    {
        var tieneAcceso = await _empresaRepository.UsuarioTieneAccesoAsync(usuarioId, empresaId);
        if (!tieneAcceso)
            throw new UnauthorizedAccessException("El usuario no tiene acceso a esta empresa.");

        if (dto.Lineas.Count == 0)
            throw new ArgumentException("Debe incluir al menos una línea de deuda.");

        var lineas = dto.Lineas.Select(l => new DeudaLinea
        {
            EmpresaId = empresaId,
            Tienda = l.Tienda.Trim(),
            Reg = l.Reg,
            Piso = l.Piso?.Trim(),
            FechaVencimiento = l.FechaVencimiento,
            Desde = l.Desde,
            Hasta = l.Hasta,
            Importe = l.Importe,
            Mes = l.Mes.Trim(),
            Anno = l.Anno,
            Moneda = l.Moneda.Trim(),
        }).ToList();

        return await _deudaRepository.GenerarLoteAsync(empresaId, lineas, cancellationToken);
    }
}
