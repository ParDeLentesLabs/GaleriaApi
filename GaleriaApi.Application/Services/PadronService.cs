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
            Piso = item.PisoNombre,
            Nombre = item.Nombre,
            Situacion = item.Situacion,
            Ruc = item.Ruc,
            Dni = item.Dni,
            RepresentanteLegal = item.RepresentanteLegal,
            Telefono = item.Telefono,
            CancelaAlquiler = item.CancelaAlquiler,
            CancelaMantenimiento = item.CancelaMantenimiento,
            Upe = item.Upe,
            Activo = item.Activo
        };
    }
}
