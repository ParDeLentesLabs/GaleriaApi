namespace GaleriaApi.Application.Dtos;

public sealed class MemorandumPreviewRequestDto
{
    public string Fecha { get; init; } = string.Empty;
    public decimal R3Desde { get; init; }
    public decimal R3Hasta { get; init; }
    public bool AgruparSaldosVencidos { get; init; }
    public bool IncluirEstadoCuenta { get; init; }
    public string? NumeroMemorandum { get; init; }
    public string? Nota { get; init; }
}
