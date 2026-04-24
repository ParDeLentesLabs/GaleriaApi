namespace GaleriaApi.Application.Dtos;

public sealed class MemorandumPreviewResponseDto
{
    public string Fecha { get; init; } = string.Empty;
    public string NumeroMemorandum { get; init; } = string.Empty;
    public bool AgruparSaldosVencidos { get; init; }
    public bool IncluirEstadoCuenta { get; init; }
    public bool UsaFiltroRelajado { get; init; }
    public string? Nota { get; init; }
    public IReadOnlyList<MemorandumPreviewItemDto> Items { get; init; } = [];
}
