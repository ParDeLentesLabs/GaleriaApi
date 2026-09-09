using GaleriaApi.Application.Dtos;
using GaleriaApi.Application.Interfaces;
using GaleriaApi.Domain.Entities;
using GaleriaApi.Domain.Interfaces.Repositories;

namespace GaleriaApi.Application.Services;

public sealed class ConceptoEgresoService : IConceptoEgresoService
{
    private readonly IConceptoEgresoRepository _repo;

    public ConceptoEgresoService(IConceptoEgresoRepository repo) => _repo = repo;

    public async Task<IReadOnlyList<ConceptoEgresoDto>> ListarAsync(int empresaId, CancellationToken ct = default)
    {
        var items = await _repo.ListarPorEmpresaAsync(empresaId, ct);
        return items.Select(ToDto).ToList();
    }

    public async Task<ConceptoEgresoDto> CrearAsync(int empresaId, SaveConceptoEgresoDto dto, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(dto.Codigo))
            throw new ArgumentException("El código es obligatorio.");
        if (string.IsNullOrWhiteSpace(dto.Cuenta))
            throw new ArgumentException("La cuenta es obligatoria.");

        var entity = ToEntity(0, empresaId, dto);
        var newId = await _repo.CrearAsync(entity, ct);
        entity.ConceptoEgresoId = newId;
        return ToDto(entity);
    }

    public async Task<ConceptoEgresoDto?> ActualizarAsync(int empresaId, int id, SaveConceptoEgresoDto dto, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(dto.Cuenta))
            throw new ArgumentException("La cuenta es obligatoria.");

        var entity = ToEntity(id, empresaId, dto);
        var actualizado = await _repo.ActualizarAsync(entity, ct);
        return actualizado ? ToDto(entity) : null;
    }

    public async Task<bool> EliminarAsync(int empresaId, int id, CancellationToken ct = default)
        => await _repo.EliminarAsync(id, empresaId, ct);

    private static ConceptoEgreso ToEntity(int id, int empresaId, SaveConceptoEgresoDto dto) => new()
    {
        ConceptoEgresoId = id,
        EmpresaId        = empresaId,
        Codigo           = dto.Codigo.Trim().ToUpperInvariant(),
        Cuenta           = dto.Cuenta.Trim().ToUpperInvariant(),
        Descripcion      = dto.Descripcion?.Trim() ?? string.Empty,
        Grupo            = dto.Grupo?.Trim().ToUpperInvariant() ?? "ALQUILER",
        Tc               = dto.Tc is "E" or "S" ? dto.Tc : "S",
        Activo           = dto.Activo,
    };

    private static ConceptoEgresoDto ToDto(ConceptoEgreso e) => new()
    {
        Id          = e.ConceptoEgresoId,
        Codigo      = e.Codigo,
        Cuenta      = e.Cuenta,
        Descripcion = e.Descripcion,
        Grupo       = e.Grupo,
        Tc          = e.Tc,
        Activo      = e.Activo,
    };
}
