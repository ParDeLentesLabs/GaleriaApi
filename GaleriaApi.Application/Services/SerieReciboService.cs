using GaleriaApi.Application.Dtos;
using GaleriaApi.Application.Interfaces;
using GaleriaApi.Domain.Entities;
using GaleriaApi.Domain.Interfaces.Repositories;

namespace GaleriaApi.Application.Services;

public sealed class SerieReciboService : ISerieReciboService
{
    private readonly ISerieReciboRepository _repo;

    public SerieReciboService(ISerieReciboRepository repo) => _repo = repo;

    public async Task<IReadOnlyList<SerieReciboDto>> ListarAsync(int empresaId, CancellationToken ct = default)
    {
        var items = await _repo.ListarPorEmpresaAsync(empresaId, ct);
        return items.Select(MapToDto).ToList();
    }

    public async Task<SerieReciboDto> CrearAsync(int empresaId, CrearSerieReciboDto dto, CancellationToken ct = default)
    {
        var entity = new SerieRecibo
        {
            EmpresaId    = empresaId,
            Codigo       = dto.Codigo.Trim().ToUpperInvariant(),
            Descripcion  = dto.Descripcion.Trim(),
            Prefijo      = dto.Prefijo.Trim().ToUpperInvariant(),
            NumeroActual = dto.NumeroActual,
            Activa       = true,
        };
        var id = await _repo.InsertarAsync(entity, ct);
        entity.SerieId = id;
        return MapToDto(entity);
    }

    public async Task<SerieReciboDto?> ActualizarAsync(int empresaId, int serieId, ActualizarSerieReciboDto dto, CancellationToken ct = default)
    {
        var entity = new SerieRecibo
        {
            SerieId      = serieId,
            EmpresaId    = empresaId,
            Descripcion  = dto.Descripcion.Trim(),
            Prefijo      = dto.Prefijo.Trim().ToUpperInvariant(),
            NumeroActual = dto.NumeroActual,
            Activa       = dto.Activa,
        };
        // El UPDATE no encuentra nada si la serie no existe o es de otra galeria: sin
        // esto la pantalla decia "guardado" y no se habia guardado nada.
        var filas = await _repo.ActualizarAsync(entity, ct);
        return filas > 0 ? MapToDto(entity) : null;
    }

    public async Task<bool> EliminarAsync(int serieId, int empresaId, CancellationToken ct = default)
        => await _repo.EliminarAsync(serieId, empresaId, ct) > 0;

    private static SerieReciboDto MapToDto(SerieRecibo e) => new()
    {
        SerieId       = e.SerieId,
        Codigo        = e.Codigo,
        Descripcion   = e.Descripcion,
        Prefijo       = e.Prefijo,
        NumeroActual  = e.NumeroActual,
        Activa        = e.Activa,
        FechaCreacion = e.FechaCreacion,
        ProximoNumero = e.ProximoNumero,
    };
}
