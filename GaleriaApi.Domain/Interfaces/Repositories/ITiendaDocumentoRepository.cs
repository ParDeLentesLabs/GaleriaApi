using GaleriaApi.Domain.Entities;

namespace GaleriaApi.Domain.Interfaces.Repositories;

public interface ITiendaDocumentoRepository
{
    Task<IReadOnlyList<TiendaDocumento>> ListarPorTiendaAsync(int tiendaId, int empresaId, CancellationToken ct = default);
    Task<TiendaDocumento?> ObtenerPorIdAsync(int docId, int tiendaId, int empresaId, CancellationToken ct = default);
    Task<int> CrearAsync(TiendaDocumento doc, CancellationToken ct = default);
    Task<bool> EliminarAsync(int docId, int tiendaId, int empresaId, CancellationToken ct = default);
    Task<int> ContarPorTipoAsync(int tiendaId, string tipo, CancellationToken ct = default);
}
