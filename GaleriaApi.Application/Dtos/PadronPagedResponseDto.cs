namespace GaleriaApi.Application.Dtos;

public sealed class PadronPagedResponseDto
{
    public IReadOnlyList<PadronDto> Items { get; init; } = [];
    public int TotalCount { get; init; }
    public int Page { get; init; }
    public int PageSize { get; init; }
    public int TotalPages { get; init; }
    public IReadOnlyList<string> Pisos { get; init; } = [];
    public IDictionary<string, int> ConteosSituacion { get; init; } = new Dictionary<string, int>();
}