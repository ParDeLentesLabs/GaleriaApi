using GaleriaApi.Application.Dtos;

namespace GaleriaApi.Application.Interfaces;

public interface IMemorandumService
{
    /// <summary>El número que le toca al próximo memorándum, sin reservarlo.</summary>
    Task<(int Numero, string Texto)> ObtenerSiguienteNumeroAsync(int usuarioId, int empresaId, int anio, CancellationToken cancellationToken = default);

    Task<MemorandumDocumentoDto> ObtenerPreviewAsync(int usuarioId, int empresaId, MemorandumPreviewRequestDto request, CancellationToken cancellationToken = default);

    /// <summary>
    /// P-05: estados de cuenta (FoxPro ctas.frx / ctas_mm.frx) sin memorándum, uno por contrato, con los datos del
    /// inquilino para la cabecera. Con tienda: sus contratos (o solo el Reg pedido). Sin tienda: los contratos vigentes,
    /// de un piso si se indica, y solo los que deben si se pide. Hasta <see cref="MemorandumService.TopeEstadosCuenta"/>.
    /// </summary>
    Task<IReadOnlyList<MemorandumCartaDto>> EstadosCuentaAsync(
        int usuarioId, int empresaId, string? grupo, string? tienda, int? reg, string? piso, bool soloConSaldo,
        CancellationToken cancellationToken = default);

    /// <summary>Arma las cartas, reserva el número y guarda lo que se imprime.</summary>
    Task<MemorandumDocumentoDto> EmitirAsync(int usuarioId, int empresaId, string? usuario, MemorandumPreviewRequestDto request, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<MemorandumEmisionResumenDto>> ListarEmisionesAsync(int usuarioId, int empresaId, int? anio, string? tipo, CancellationToken cancellationToken = default);

    Task<MemorandumDocumentoDto?> ObtenerEmisionAsync(int usuarioId, int empresaId, int id, CancellationToken cancellationToken = default);
}
