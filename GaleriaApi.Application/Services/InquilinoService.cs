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
    private readonly IPadronRepository _padronRepository;

    public InquilinoService(IInquilinoRepository inquilinoRepository, IEmpresaRepository empresaRepository, IPadronRepository padronRepository)
    {
        _inquilinoRepository = inquilinoRepository;
        _empresaRepository = empresaRepository;
        _padronRepository = padronRepository;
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

    public async Task<int> SincronizarDesdePadronAsync(int usuarioId, int empresaId, CancellationToken cancellationToken = default)
    {
        await ValidarAccesoAsync(usuarioId, empresaId);

        var existentes = (await _inquilinoRepository.ListarPorEmpresaAsync(empresaId, cancellationToken)).ToList();
        var padron     = await _padronRepository.ListarPorEmpresaAsync(empresaId, cancellationToken);

        // Una persona puede tener múltiples filas en Padron (un contrato por fila).
        // Deduplica por DNI cuando existe, o por Nombre como fallback, quedando con
        // el registro más reciente (PadronId mayor) como representante.
        var padronUnico = padron
            .Where(r => !string.IsNullOrWhiteSpace(r.Nombre) &&
                        !string.Equals(r.Nombre.Trim(), "LIBRE", StringComparison.OrdinalIgnoreCase))
            .GroupBy(r =>
            {
                var dni = r.Dni?.Trim();
                return !string.IsNullOrEmpty(dni)
                    ? "dni:" + dni.ToUpperInvariant()
                    : "nom:" + NormalizarTexto(r.Nombre);
            })
            .Select(g => g.OrderByDescending(r => r.PadronId).First())
            .ToList();

        var creados = 0;

        foreach (var registro in padronUnico)
        {
            if (existenInquilinoParecido(registro, existentes))
                continue;

            var dto = new InquilinoSaveDto
            {
                Nombre = registro.Nombre!.Trim(),
                Situacion = string.IsNullOrWhiteSpace(registro.Situacion) ? "ACTUAL" : registro.Situacion.Trim(),
                Ruc = registro.Ruc?.Trim(),
                Dni = registro.Dni?.Trim(),
                RepresentanteLegal = registro.RepresentanteLegal?.Trim(),
                Telefono = registro.Telefono?.Trim(),
                Celular = registro.Celular?.Trim(),
                Fax = registro.Fax?.Trim(),
                Direccion = registro.Direccion?.Trim(),
                Activo = registro.Activo ? "S" : "N",
                Observaciones = $"Sincronizado desde padrón: {registro.Puesto}"
            };

            await _inquilinoRepository.CrearAsync(empresaId, MapToEntity(dto), cancellationToken);

            // Actualiza la lista en memoria para que iteraciones posteriores vean el nuevo registro
            existentes.Add(new Inquilino { Nombre = dto.Nombre, Ruc = dto.Ruc, Dni = dto.Dni });
            creados++;
        }

        return creados;
    }

    private static bool existenInquilinoParecido(Padron registro, IReadOnlyList<Inquilino> existentes)
    {
        var nombrePadron = NormalizarTexto(registro.Nombre);
        var rucPadron = registro.Ruc?.Trim();
        var dniPadron = registro.Dni?.Trim();

        foreach (var item in existentes)
        {
            if (!string.IsNullOrWhiteSpace(rucPadron) && !string.IsNullOrWhiteSpace(item.Ruc) &&
                string.Equals(item.Ruc.Trim(), rucPadron, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }

            if (!string.IsNullOrWhiteSpace(dniPadron) && !string.IsNullOrWhiteSpace(item.Dni) &&
                string.Equals(item.Dni.Trim(), dniPadron, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }

            if (!string.IsNullOrWhiteSpace(nombrePadron) &&
                string.Equals(NormalizarTexto(item.Nombre), nombrePadron, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    private static string NormalizarTexto(string? texto)
    {
        if (string.IsNullOrWhiteSpace(texto))
            return string.Empty;

        return string.Join(" ", texto.Trim().ToUpperInvariant().Split(' ', StringSplitOptions.RemoveEmptyEntries));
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
        Ce = item.Ce,
        RepresentanteLegal = item.RepresentanteLegal,
        Telefono = item.Telefono,
        Celular = item.Celular,
        Fax = item.Fax,
        Direccion = item.Direccion,
        Activo = item.Activo,
        Observaciones = item.Observaciones,
        FechaCreacion = item.FechaCreacion,
        FechaModificacion = item.FechaModificacion,
        Version = item.Version,
    };

    private static Inquilino MapToEntity(InquilinoSaveDto dto) => new()
    {
        Nombre = dto.Nombre.Trim(),
        Situacion = dto.Situacion,
        Ruc = dto.Ruc?.Trim(),
        Dni = dto.Dni?.Trim(),
        Ce = dto.Ce?.Trim(),
        RepresentanteLegal = dto.RepresentanteLegal?.Trim(),
        Telefono = dto.Telefono?.Trim(),
        Celular = dto.Celular?.Trim(),
        Fax = dto.Fax?.Trim(),
        Direccion = dto.Direccion?.Trim(),
        Activo = dto.Activo ?? "S",
        Observaciones = dto.Observaciones?.Trim(),
        Version = dto.Version,
    };
}
