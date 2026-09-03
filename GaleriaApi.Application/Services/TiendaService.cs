using GaleriaApi.Application.Dtos;
using GaleriaApi.Application.Interfaces;
using GaleriaApi.Domain.Interfaces.Repositories;

namespace GaleriaApi.Application.Services;

public sealed class TiendaService : ITiendaService
{
    private readonly ITiendaRepository _tiendaRepository;

    public TiendaService(ITiendaRepository tiendaRepository)
    {
        _tiendaRepository = tiendaRepository;
    }

    public async Task<IReadOnlyList<TiendaDto>> GetAllAsync(int empresaId, CancellationToken cancellationToken = default)
    {
        var tiendas = await _tiendaRepository.GetAllAsync(empresaId, cancellationToken);

        return tiendas
            .Select(x => new TiendaDto
            {
                Id = x.Id,
                NombreComercial = x.NombreComercial,
                Activa = x.Activa
            })
            .ToList();
    }
}
