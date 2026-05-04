using GaleriaApi.Application.Dtos;

namespace GaleriaApi.Application.Interfaces;

public interface ILocalComercialService
{
    Task<IReadOnlyList<LocalComercialDto>> ListarPorEmpresaAsync(int usuarioId, int empresaId, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<LocalComercialDto>> ListarPorPisoAsync(int usuarioId, int empresaId, int pisoId, CancellationToken cancellationToken = default);
    Task<LocalComercialDto?> ObtenerPorIdAsync(int usuarioId, int empresaId, int tiendaId, CancellationToken cancellationToken = default);
    Task<LocalComercialDto> CrearAsync(int usuarioId, int empresaId, LocalComercialSaveDto dto, CancellationToken cancellationToken = default);
    Task<LocalComercialDto?> ActualizarAsync(int usuarioId, int empresaId, int tiendaId, LocalComercialSaveDto dto, CancellationToken cancellationToken = default);
    Task<bool> EliminarAsync(int usuarioId, int empresaId, int tiendaId, CancellationToken cancellationToken = default);
}
