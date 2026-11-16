namespace GaleriaApi.Application.Dtos;

/// <summary>Qué memorándum se arma: de alquiler (por R3) o de mantenimiento (por mes).</summary>
public sealed class MemorandumPreviewRequestDto
{
    /// <summary>ALQUILER (por defecto) o MANTENIMIENTO.</summary>
    public string? Tipo { get; init; }

    /// <summary>Fecha de la carta (yyyy-MM-dd o dd/MM/yyyy). Vacía: hoy en Lima.</summary>
    public string? Fecha { get; init; }

    /// <summary>Alquiler: rango de R3 (meses vencidos sin pagar).</summary>
    public decimal R3Desde { get; init; } = 1;
    public decimal R3Hasta { get; init; } = 999;

    /// <summary>Alquiler: suma los demás contratos con saldo de esas tiendas («incluye y agrupa saldos de contratos vencidos»).</summary>
    public bool AgruparSaldosVencidos { get; init; }

    /// <summary>Adjunta a cada carta el estado de cuenta del contrato.</summary>
    public bool IncluirEstadoCuenta { get; init; }

    public string? NumeroMemorandum { get; init; }
    public string? Nota { get; init; }

    /// <summary>La nota se imprime solo si se marca (FoxPro «incluye nota»).</summary>
    public bool IncluirNota { get; init; }

    /// <summary>Mantenimiento: mes y año del cuadro.</summary>
    public int? Mes { get; init; }
    public int? Anno { get; init; }

    /// <summary>Mantenimiento: solo los contratos con cargo en el mes, como el cuadro de FoxPro.</summary>
    public bool SoloConCargoMes { get; init; } = true;

    /// <summary>Solo esta tienda.</summary>
    public string? Tienda { get; init; }

    /// <summary>Solo estas cartas (<see cref="MemorandumCartaDto.CartaId"/>). Vacío: todas.</summary>
    public IReadOnlyList<string>? Cartas { get; init; }
}
