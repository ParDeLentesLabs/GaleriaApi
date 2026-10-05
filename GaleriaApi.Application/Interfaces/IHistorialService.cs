using GaleriaApi.Domain.Entities;

namespace GaleriaApi.Application.Interfaces;

/// <summary>El historial de un cliente o de una tienda: todo lo que pasó con ella, en un solo lugar. Solo consulta.</summary>
public interface IHistorialService
{
    /// <summary>Personas y tiendas que coinciden con lo escrito. Con menos de dos letras no hay nada que buscar.</summary>
    Task<HistorialBusqueda> BuscarAsync(int usuarioId, int empresaId, string? texto, CancellationToken cancellationToken = default);

    /// <summary>
    /// La ficha de una persona por su clave («D:45678901», «R:2060…», «I:7031» o «N:NOMBRE»). Null si no hay nadie con esa clave;
    /// <see cref="ArgumentException"/> si la clave no tiene el formato.
    /// </summary>
    Task<HistorialPersona?> ObtenerPersonaAsync(int usuarioId, int empresaId, string? clave, CancellationToken cancellationToken = default);

    /// <summary>La ficha de una tienda por su código. Null si la galería no tiene esa tienda.</summary>
    Task<HistorialTienda?> ObtenerTiendaAsync(int usuarioId, int empresaId, string? codigo, CancellationToken cancellationToken = default);
}
