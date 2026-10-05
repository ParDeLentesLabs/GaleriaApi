using GaleriaApi.Application.Interfaces;
using GaleriaApi.Domain.Entities;
using GaleriaApi.Domain.Interfaces.Repositories;
using GaleriaApi.Domain.Interfaces.Repositories.Auth;
using GaleriaApi.Domain.Services;

namespace GaleriaApi.Application.Services;

public sealed class HistorialService : IHistorialService
{
    /// <summary>Resultados de cada lista de la búsqueda (personas y tiendas).</summary>
    public const int ResultadosPorLista = 25;

    /// <summary>Con menos letras la búsqueda trae media galería: no se hace.</summary>
    public const int MinimoDeLetras = 2;

    private const int LargoMaximoDelTexto = 100;

    private readonly IHistorialRepository _historialRepository;
    private readonly IEmpresaRepository _empresaRepository;

    public HistorialService(IHistorialRepository historialRepository, IEmpresaRepository empresaRepository)
    {
        _historialRepository = historialRepository;
        _empresaRepository = empresaRepository;
    }

    public async Task<HistorialBusqueda> BuscarAsync(int usuarioId, int empresaId, string? texto, CancellationToken cancellationToken = default)
    {
        await ValidarAccesoEmpresaAsync(usuarioId, empresaId);

        var buscado = (texto ?? string.Empty).Trim();
        if (buscado.Length > LargoMaximoDelTexto) buscado = buscado[..LargoMaximoDelTexto];
        if (buscado.Length < MinimoDeLetras) return new HistorialBusqueda([], []);

        return await _historialRepository.BuscarAsync(empresaId, buscado, ResultadosPorLista, cancellationToken);
    }

    public async Task<HistorialPersona?> ObtenerPersonaAsync(int usuarioId, int empresaId, string? clave, CancellationToken cancellationToken = default)
    {
        await ValidarAccesoEmpresaAsync(usuarioId, empresaId);

        var parseada = ClaveHistorial.Parsear(clave)
            ?? throw new ArgumentException("La clave de la persona no es válida.");
        return await _historialRepository.ObtenerPersonaAsync(empresaId, parseada, cancellationToken);
    }

    public async Task<HistorialTienda?> ObtenerTiendaAsync(int usuarioId, int empresaId, string? codigo, CancellationToken cancellationToken = default)
    {
        await ValidarAccesoEmpresaAsync(usuarioId, empresaId);

        var limpio = (codigo ?? string.Empty).Trim();
        if (limpio.Length == 0 || limpio.Length > LargoMaximoDelTexto)
        {
            throw new ArgumentException("El código de la tienda no es válido.");
        }

        return await _historialRepository.ObtenerTiendaAsync(empresaId, limpio, cancellationToken);
    }

    private async Task ValidarAccesoEmpresaAsync(int usuarioId, int empresaId)
    {
        if (!await _empresaRepository.UsuarioTieneAccesoAsync(usuarioId, empresaId))
        {
            throw new UnauthorizedAccessException("Usuario sin acceso a la galeria seleccionada.");
        }
    }
}
