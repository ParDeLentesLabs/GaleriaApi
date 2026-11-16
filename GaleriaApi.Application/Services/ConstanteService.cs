using GaleriaApi.Application.Dtos;
using GaleriaApi.Application.Interfaces;
using GaleriaApi.Domain.Entities;
using GaleriaApi.Domain.Interfaces.Repositories;

namespace GaleriaApi.Application.Services;

public sealed class ConstanteService : IConstanteService
{
    private readonly IConstanteRepository _repo;

    public ConstanteService(IConstanteRepository repo) => _repo = repo;

    public async Task<IReadOnlyList<ConstanteDto>> ListarAsync(int empresaId, CancellationToken ct = default)
    {
        var items = await _repo.ListarPorEmpresaAsync(empresaId, ct);
        return items.Select(MapToDto).ToList();
    }

    public async Task<ConstanteDto?> ObtenerPorClaveAsync(int empresaId, string clave, CancellationToken ct = default)
    {
        var item = await _repo.ObtenerPorClaveAsync(empresaId, clave.Trim().ToUpperInvariant(), ct);
        return item is null ? null : MapToDto(item);
    }

    public async Task<ConstanteDto> ActualizarAsync(int empresaId, string clave, string valor, CancellationToken ct = default)
    {
        clave = clave.Trim().ToUpperInvariant();
        await _repo.ActualizarAsync(empresaId, clave, valor.Trim(), ct);
        var updated = await _repo.ObtenerPorClaveAsync(empresaId, clave, ct)
            ?? throw new InvalidOperationException($"Constante '{clave}' no encontrada.");
        return MapToDto(updated);
    }

    public async Task<ConstanteDto> CrearAsync(int empresaId, CrearConstanteDto dto, CancellationToken ct = default)
    {
        var entity = new Constante
        {
            EmpresaId   = empresaId,
            Clave       = dto.Clave.Trim().ToUpperInvariant(),
            Valor       = dto.Valor.Trim(),
            Descripcion = dto.Descripcion.Trim(),
            Grupo       = dto.Grupo.Trim().ToUpperInvariant(),
        };
        var id = await _repo.InsertarAsync(entity, ct);
        entity.ConstanteId = id;
        return MapToDto(entity);
    }

    public async Task<bool> EliminarAsync(int constanteId, int empresaId, CancellationToken ct = default)
        => await _repo.EliminarAsync(constanteId, empresaId, ct) > 0;

    private static ConstanteDto MapToDto(Constante e) => new()
    {
        ConstanteId       = e.ConstanteId,
        Clave             = e.Clave,
        Valor             = e.Valor,
        Descripcion       = e.Descripcion,
        Grupo             = e.Grupo,
        FechaModificacion = e.FechaModificacion,
    };
}
