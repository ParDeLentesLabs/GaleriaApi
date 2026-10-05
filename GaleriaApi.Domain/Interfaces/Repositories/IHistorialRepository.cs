using GaleriaApi.Domain.Entities;
using GaleriaApi.Domain.Services;

namespace GaleriaApi.Domain.Interfaces.Repositories;

/// <summary>Consultas del historial de un cliente o de una tienda. Solo lee.</summary>
public interface IHistorialRepository
{
    /// <summary>Personas (por nombre, DNI, RUC o CE) y tiendas (por código o nombre) que coinciden con el texto.</summary>
    Task<HistorialBusqueda> BuscarAsync(int empresaId, string texto, int maximo, CancellationToken cancellationToken = default);

    /// <summary>La ficha completa de una persona. Null si no hay nada con esa clave.</summary>
    Task<HistorialPersona?> ObtenerPersonaAsync(int empresaId, ClavePersona clave, CancellationToken cancellationToken = default);

    /// <summary>La ficha completa de una tienda. Null si no hay nada con ese código.</summary>
    Task<HistorialTienda?> ObtenerTiendaAsync(int empresaId, string codigo, CancellationToken cancellationToken = default);
}
