using GaleriaApi.Application.Dtos;
using GaleriaApi.Application.Interfaces;
using GaleriaApi.Domain.Entities;
using GaleriaApi.Domain.Interfaces.Repositories;
using GaleriaApi.Domain.Interfaces.Repositories.Auth;

namespace GaleriaApi.Application.Services;

public sealed class InquilinoService : IInquilinoService
{
    private readonly IInquilinoRepository _inquilinoRepository;
    private readonly IEmpresaRepository _empresaRepository;

    public InquilinoService(IInquilinoRepository inquilinoRepository, IEmpresaRepository empresaRepository)
    {
        _inquilinoRepository = inquilinoRepository;
        _empresaRepository = empresaRepository;
    }

    public async Task<IReadOnlyList<InquilinoDto>> ListarPorEmpresaAsync(int usuarioId, int empresaId, CancellationToken cancellationToken = default)
    {
        await ValidarAccesoAsync(usuarioId, empresaId);
        var items = await _inquilinoRepository.ListarPorEmpresaAsync(empresaId, cancellationToken);
        return items.Select(MapToDto).ToList();
    }

    public async Task<InquilinoDto?> ObtenerPorIdAsync(int usuarioId, int empresaId, int inquilinoId, CancellationToken cancellationToken = default)
    {
        await ValidarAccesoAsync(usuarioId, empresaId);
        var item = await _inquilinoRepository.ObtenerPorIdAsync(inquilinoId, empresaId, cancellationToken);
        return item is null ? null : MapToDto(item);
    }

    public async Task<int> CrearAsync(int usuarioId, int empresaId, InquilinoSaveDto dto, CancellationToken cancellationToken = default)
    {
        await ValidarAccesoAsync(usuarioId, empresaId);
        return await _inquilinoRepository.CrearAsync(empresaId, MapToEntity(dto), cancellationToken);
    }

    public async Task<bool> ActualizarAsync(int usuarioId, int empresaId, int inquilinoId, InquilinoSaveDto dto, CancellationToken cancellationToken = default)
    {
        await ValidarAccesoAsync(usuarioId, empresaId);
        return await _inquilinoRepository.ActualizarAsync(empresaId, inquilinoId, MapToEntity(dto), cancellationToken);
    }

    public async Task<bool> EliminarAsync(int usuarioId, int empresaId, int inquilinoId, CancellationToken cancellationToken = default)
    {
        await ValidarAccesoAsync(usuarioId, empresaId);
        return await _inquilinoRepository.EliminarAsync(empresaId, inquilinoId, cancellationToken);
    }

    private async Task ValidarAccesoAsync(int usuarioId, int empresaId)
    {
        var tieneAcceso = await _empresaRepository.UsuarioTieneAccesoAsync(usuarioId, empresaId);
        if (!tieneAcceso)
            throw new UnauthorizedAccessException("Usuario sin acceso a la galeria seleccionada.");
    }

    private static InquilinoDto MapToDto(Inquilino item) => new()
    {
        Id = item.InquilinoId,
        EmpresaId = item.EmpresaId,
        Nombre = item.Nombre,
        Situacion = item.Situacion,
        Ruc = item.Ruc,
        Dni = item.Dni,
        RepresentanteLegal = item.RepresentanteLegal,
        Telefono = item.Telefono,
        Celular = item.Celular,
        Fax = item.Fax,
        Direccion = item.Direccion,
        Activo = item.Activo,
        Observaciones = item.Observaciones,
        FechaCreacion = item.FechaCreacion,
        FechaModificacion = item.FechaModificacion,
    };

    private static Inquilino MapToEntity(InquilinoSaveDto dto) => new()
    {
        Nombre = dto.Nombre.Trim(),
        Situacion = dto.Situacion,
        Ruc = dto.Ruc?.Trim(),
        Dni = dto.Dni?.Trim(),
        RepresentanteLegal = dto.RepresentanteLegal?.Trim(),
        Telefono = dto.Telefono?.Trim(),
        Celular = dto.Celular?.Trim(),
        Fax = dto.Fax?.Trim(),
        Direccion = dto.Direccion?.Trim(),
        Activo = dto.Activo ?? "S",
        Observaciones = dto.Observaciones?.Trim(),
    };
}
