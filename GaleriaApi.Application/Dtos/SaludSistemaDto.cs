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

/// <summary>
/// Memoria de la instancia SQL Server (sys.dm_os_sys_memory, sys.dm_os_performance_counters).
/// Requiere el permiso VIEW SERVER STATE en el login de la conexión.
/// </summary>
public record SqlMemoriaDto
{
    public bool Disponible { get; init; } = true;
    public string? MensajeError { get; init; }
    /// <summary>RAM que SQL Server considera suya (en contenedor Linux: ~80 % del host).</summary>
    public double RamVistaMB { get; init; }
    public double RamDisponibleMB { get; init; }
    /// <summary>null = sin límite configurado (valor por defecto 2147483647).</summary>
    public double? MaxServerMemoryMB { get; init; }
    /// <summary>Memoria que el motor quiere llegar a usar.</summary>
    public double TargetMB { get; init; }
    /// <summary>Memoria que el motor usa ahora.</summary>
    public double TotalMB { get; init; }
    public double CacheDatosMB { get; init; }
    /// <summary>Segundos que una página sobrevive en caché; &lt; 300 indica presión de memoria.</summary>
    public long PageLifeExpectancySeg { get; init; }
    /// <summary>Valor sugerido para 'max server memory' según el tamaño real de los datos.</summary>
    public double RecomendadoMB { get; init; }
    public string CriterioRecomendacion { get; init; } = "";
    public string Estado { get; init; } = "ok";
}

public record BaseDatosMetricaDto
{
    public string Nombre { get; init; } = "";
    public string Recovery { get; init; } = "";
    /// <summary>Tamaño reservado de los archivos de datos (.mdf/.ndf).</summary>
    public double DatosMB { get; init; }
    /// <summary>Páginas realmente ocupadas dentro de los archivos de datos.</summary>
    public double? DatosUsadosMB { get; init; }
    /// <summary>Tamaño del archivo de log (.ldf).</summary>
    public double LogMB { get; init; }
    public double? LogUsadoPct { get; init; }
    public bool EsAplicacion { get; init; }
    public string Estado { get; init; } = "ok";
    public string? Observacion { get; init; }
}

public record TablaMetricaDto
{
    public string Nombre { get; init; } = "";
    public long Filas { get; init; }
    public double TotalMB { get; init; }
}

/// <summary>Un punto del historial de crecimiento (una fila por base y por día UTC).</summary>
public record CrecimientoPuntoDto
{
    public DateTime FechaUtc { get; init; }
    public string BaseDatos { get; init; } = "";
    public double DatosMB { get; init; }
    public double? DatosUsadosMB { get; init; }
    public double LogMB { get; init; }
}

public record SqlServerMetricasDto
{
    public bool Disponible { get; init; } = true;
    public string? MensajeError { get; init; }
    public string? Version { get; init; }
    public DateTime? InicioServicio { get; init; }
    public string BaseAplicacion { get; init; } = "";
    public SqlMemoriaDto Memoria { get; init; } = new();
    public IReadOnlyList<BaseDatosMetricaDto> BasesDatos { get; init; } = Array.Empty<BaseDatosMetricaDto>();
    public IReadOnlyList<TablaMetricaDto> TablasMasGrandes { get; init; } = Array.Empty<TablaMetricaDto>();
    public IReadOnlyList<CrecimientoPuntoDto> Crecimiento { get; init; } = Array.Empty<CrecimientoPuntoDto>();
    /// <summary>MB por mes estimados a partir del historial (null si aún no hay 2 días de datos).</summary>
    public double? CrecimientoMBPorMes { get; init; }
    public IReadOnlyList<string> Recomendaciones { get; init; } = Array.Empty<string>();
}

/// <summary>Un punto de configuracion de la galeria y si esta listo para operar.</summary>
public record RevisionConfiguracionDto
{
    public string Nombre { get; init; } = "";
    /// <summary>ok | aviso</summary>
    public string Estado { get; init; } = "ok";
    public string Detalle { get; init; } = "";
    /// <summary>Pantalla donde se corrige.</summary>
    public string? Ruta { get; init; }
}

public record SaludSistemaDto
{
    public DiskMetricDto DiscoServidor { get; init; } = new();
    public DiskMetricDto DiscoUploads { get; init; } = new();
    public DiskMetricDto DiscoBaseDatos { get; init; } = new();
    public SqlServerMetricasDto SqlServer { get; init; } = new();
    public DateTime ConsultadoEn { get; init; } = DateTime.UtcNow;
    public string Entorno { get; init; } = "";
    /// <summary>Catalogos y datos que la galeria necesita para operar sin tropiezos.</summary>
    public IReadOnlyList<RevisionConfiguracionDto> Configuracion { get; init; } = Array.Empty<RevisionConfiguracionDto>();
}
