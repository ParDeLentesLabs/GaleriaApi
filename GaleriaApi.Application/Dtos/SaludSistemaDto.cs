namespace GaleriaApi.Application.Dtos;

public record DiskMetricDto
{
    public double TotalGB { get; init; }
    public double UsadoGB { get; init; }
    public double LibreGB { get; init; }
    public double PorcentajeUso { get; init; }
    public string Estado { get; init; } = "ok";
    public int? Archivos { get; init; }
    public bool Disponible { get; init; } = true;
    public string? MensajeError { get; init; }
}

public record SaludSistemaDto
{
    public DiskMetricDto DiscoServidor { get; init; } = new();
    public DiskMetricDto DiscoUploads { get; init; } = new();
    public DiskMetricDto DiscoBaseDatos { get; init; } = new();
    public DateTime ConsultadoEn { get; init; } = DateTime.UtcNow;
    public string Entorno { get; init; } = "";
}
