using GaleriaApi.Application.Dtos;
using GaleriaApi.Application.Interfaces;
using GaleriaApi.Domain.Entities;
using GaleriaApi.Domain.Interfaces.Repositories;
using GaleriaApi.Domain.Interfaces.Repositories.Auth;

namespace GaleriaApi.Application.Services;

public sealed class PisoService : IPisoService
{
    private readonly IPisoRepository _pisoRepository;
    private readonly IEmpresaRepository _empresaRepository;

    public PisoService(IPisoRepository pisoRepository, IEmpresaRepository empresaRepository)
    {
        _pisoRepository = pisoRepository;
        _empresaRepository = empresaRepository;
    }

    public async Task<IReadOnlyList<PisoDto>> ListarPorEmpresaAsync(int usuarioId, int empresaId, CancellationToken cancellationToken = default)
    {
        await ValidarAccesoEmpresaAsync(usuarioId, empresaId);

        var pisos = await _pisoRepository.ListarPorEmpresaAsync(empresaId, cancellationToken);
        return pisos.Select(MapToDto).ToList();
    }

    public async Task<PisoDto?> ObtenerPorIdAsync(int usuarioId, int empresaId, int pisoId, CancellationToken cancellationToken = default)
    {
        await ValidarAccesoEmpresaAsync(usuarioId, empresaId);

        var piso = await _pisoRepository.ObtenerPorIdAsync(pisoId, cancellationToken);
        if (piso is null || piso.EmpresaId != empresaId)
        {
            return null;
        }

        return MapToDto(piso);
    }

    public async Task<PisoDto> CrearAsync(int usuarioId, int empresaId, PisoCreateRequestDto request, CancellationToken cancellationToken = default)
    {
        await ValidarAccesoEmpresaAsync(usuarioId, empresaId);

        if (await _pisoRepository.ExisteNumeroAsync(empresaId, request.Numero, null, cancellationToken))
        {
            throw new InvalidOperationException($"Ya existe un piso con el numero {request.Numero} en esta galeria.");
        }

        var piso = new Piso
        {
            Nombre = request.Nombre.Trim(),
            Numero = request.Numero,
            Descripcion = request.Descripcion?.Trim(),
            EsSotano = request.Numero < 0,
            TipoSotanoId = null,
            Estado = request.Activo ?? true,
            EmpresaId = empresaId
        };

        var id = await _pisoRepository.CrearAsync(piso, cancellationToken);
        var creado = await _pisoRepository.ObtenerPorIdAsync(id, cancellationToken)
                     ?? throw new InvalidOperationException("No se pudo obtener el piso creado.");

        return MapToDto(creado);
    }

    public async Task<PisoDto> ActualizarAsync(int usuarioId, int empresaId, int pisoId, PisoUpdateRequestDto request, CancellationToken cancellationToken = default)
    {
        await ValidarAccesoEmpresaAsync(usuarioId, empresaId);

        var actual = await _pisoRepository.ObtenerPorIdAsync(pisoId, cancellationToken);
        if (actual is null || actual.EmpresaId != empresaId)
        {
            throw new InvalidOperationException("Piso no encontrado para esta galeria.");
        }

        if (await _pisoRepository.ExisteNumeroAsync(empresaId, request.Numero, pisoId, cancellationToken))
        {
            throw new InvalidOperationException($"Ya existe un piso con el numero {request.Numero} en esta galeria.");
        }

        actual.Nombre = request.Nombre.Trim();
        actual.Numero = request.Numero;
        actual.Descripcion = request.Descripcion?.Trim();
        actual.EsSotano = request.Numero < 0;
        actual.TipoSotanoId = null;
        actual.Estado = request.Activo;
        // S-32: se compara con la versión que tenía la ficha al abrirla, no con la recién leída.
        actual.Version = request.Version;

        var updated = await _pisoRepository.ActualizarAsync(actual, cancellationToken);
        if (!updated)
        {
            throw new InvalidOperationException("No se pudo actualizar el piso.");
        }

        var actualizado = await _pisoRepository.ObtenerPorIdAsync(pisoId, cancellationToken)
                          ?? throw new InvalidOperationException("No se pudo obtener el piso actualizado.");

        return MapToDto(actualizado);
    }

    public async Task<bool> EliminarAsync(int usuarioId, int empresaId, int pisoId, CancellationToken cancellationToken = default)
    {
        await ValidarAccesoEmpresaAsync(usuarioId, empresaId);

        return await _pisoRepository.EliminarAsync(pisoId, empresaId, cancellationToken);
    }

    public async Task<IReadOnlyList<PisoDto>> CrearRangoAsync(int usuarioId, int empresaId, PisoBatchCreateRequestDto request, CancellationToken cancellationToken = default)
    {
        await ValidarAccesoEmpresaAsync(usuarioId, empresaId);

        var minimo = request.PisoMinimo;
        var maximo = request.PisoMaximo;
        if (minimo > maximo)
        {
            throw new InvalidOperationException("El piso minimo no puede ser mayor que el maximo.");
        }

        if (await _pisoRepository.ExisteNumeroEnRangoAsync(empresaId, minimo, maximo, request.IncluirPlantaBaja, cancellationToken))
        {
            throw new InvalidOperationException("El rango indicado contiene pisos existentes.");
        }

        var pisos = await _pisoRepository.CrearRangoAsync(empresaId, minimo, maximo, request.IncluirPlantaBaja, cancellationToken);
        return pisos.Select(MapToDto).ToList();
    }

    private async Task ValidarAccesoEmpresaAsync(int usuarioId, int empresaId)
    {
        var tieneAcceso = await _empresaRepository.UsuarioTieneAccesoAsync(usuarioId, empresaId);
        if (!tieneAcceso)
        {
            throw new UnauthorizedAccessException("Usuario sin acceso a la galeria seleccionada.");
        }
    }

    private static PisoDto MapToDto(Piso piso)
    {
        return new PisoDto
        {
            Id = piso.PisoId,
            Nombre = piso.Nombre,
            Numero = piso.Numero,
            Descripcion = piso.Descripcion,
            Activo = piso.Estado,
            EsSotano = piso.EsSotano,
            TipoSotanoId = piso.TipoSotanoId,
            EmpresaId = piso.EmpresaId,
            FechaCreacion = piso.FechaCreacion,
            FechaModificacion = piso.FechaModificacion,
            Version = piso.Version
        };
    }
}
