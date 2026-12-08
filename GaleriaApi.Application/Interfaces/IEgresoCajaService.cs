using GaleriaApi.Application.Dtos;

namespace GaleriaApi.Application.Interfaces;

public interface IEgresoCajaService
{
    Task<EgresoCajaDto?> ObtenerPorReciboAsync(int usuarioId, int empresaId, string recibo, CancellationToken cancellationToken = default);
    Task<EgresoCajaDto> GrabarAsync(int usuarioId, int empresaId, GrabarEgresoCajaDto dto, string usuario, CancellationToken cancellationToken = default, bool esAdministrador = false);
    Task<bool> AnularAsync(int usuarioId, int empresaId, string recibo, string usuario, string? motivo = null, CancellationToken cancellationToken = default);
}