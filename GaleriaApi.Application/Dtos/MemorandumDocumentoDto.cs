namespace GaleriaApi.Application.Dtos;

/// <summary>Un memorándum listo para imprimir: sus cartas y, si se emitió, su registro.</summary>
public sealed class MemorandumDocumentoDto
{
    /// <summary>Id del registro; null en la vista previa.</summary>
    public int? Id { get; init; }
    public string Tipo { get; init; } = "ALQUILER";
    public int Anio { get; init; }
    public string Numero { get; init; } = string.Empty;
    public DateTime Fecha { get; init; }
    /// <summary>«19 de Setiembre del 2026».</summary>
    public string FechaTexto { get; init; } = string.Empty;
    /// <summary>Mantenimiento: «SETIEMBRE 2026».</summary>
    public string? Periodo { get; init; }
    public DateTime? LecturaHasta { get; init; }
    public string? Nota { get; init; }
    public bool IncluirNota { get; init; }
    public bool IncluirEstadoCuenta { get; init; }
    public string Criterio { get; init; } = string.Empty;
    public IReadOnlyList<MemorandumCartaDto> Cartas { get; init; } = [];
    public decimal TotalSoles { get; init; }
    public decimal TotalDolares { get; init; }
    public bool Emitido { get; init; }
    /// <summary>Hora de Lima.</summary>
    public DateTime? FechaEmision { get; init; }
    public string? Usuario { get; init; }
}

/// <summary>Una carta: un inquilino con lo que se le reclama.</summary>
public sealed class MemorandumCartaDto
{
    /// <summary>Identifica la carta dentro del memorándum (para elegir cuáles se emiten).</summary>
    public string CartaId { get; init; } = string.Empty;
    /// <summary>El inquilino: D:dni, R:ruc, I:ficha o N:nombre.</summary>
    public string Clave { get; init; } = string.Empty;
    public string Nombre { get; init; } = string.Empty;
    public string Tiendas { get; init; } = string.Empty;
    public string? Piso { get; init; }
    public string? Dni { get; init; }
    public string? Ruc { get; init; }
    public string? RepresentanteLegal { get; init; }
    public IReadOnlyList<MemorandumLineaDto> Lineas { get; init; } = [];
    public decimal TotalSoles { get; init; }
    public decimal TotalDolares { get; init; }
    public IReadOnlyList<EstadoCuentaMemoDto> EstadosCuenta { get; init; } = [];

    /// <summary>
    /// Último memorándum del mismo tipo que recibió este inquilino. Si <see cref="SinCambios"/>
    /// es true, lo vencido es exactamente lo de esa carta: conviene reimprimirla en vez de
    /// emitir otra con un número nuevo.
    /// </summary>
    public string? UltimoMemoNumero { get; init; }
    public DateTime? UltimoMemoFecha { get; init; }
    public decimal UltimoMemoSoles { get; init; }
    public decimal UltimoMemoDolares { get; init; }
    public int? UltimoMemoId { get; init; }
    public bool SinCambios { get; init; }
}

/// <summary>Un contrato dentro de la carta.</summary>
public sealed class MemorandumLineaDto
{
    public string Tienda { get; init; } = string.Empty;
    public int Reg { get; init; }
    public string? Piso { get; init; }
    public DateTime? FechaInicio { get; init; }
    public DateTime? FechaFin { get; init; }
    public string Moneda { get; init; } = "SOLES";
    /// <summary>Alquiler: total según contrato. Mantenimiento: lo cargado hasta el mes.</summary>
    public decimal Total { get; init; }
    public decimal ACuenta { get; init; }
    /// <summary>Alquiler: total a pagar al vencimiento del contrato. Mantenimiento: total deuda.</summary>
    public decimal Saldo { get; init; }
    /// <summary>Lo vencido pendiente de pago: es lo que suma el TOTAL de la carta.</summary>
    public decimal DeudaVencida { get; init; }
    public decimal R3 { get; init; }
    public string? Periodo { get; init; }
    public DateTime? LecturaHasta { get; init; }
    /// <summary>Mantenimiento: cargos del mes.</summary>
    public decimal TotalMes { get; init; }
    /// <summary>Mantenimiento: lo que quedó sin pagar de los meses anteriores.</summary>
    public decimal DeudaAnterior { get; init; }
}

/// <summary>Estado de cuenta de un contrato para adjuntar a la carta (FoxPro ctas.frx / ctas_mm.frx).</summary>
public sealed class EstadoCuentaMemoDto
{
    public string Tienda { get; init; } = string.Empty;
    public int Reg { get; init; }
    public string Grupo { get; init; } = string.Empty;
    public string Moneda { get; init; } = "SOLES";
    public IReadOnlyList<EstadoCuentaLineaDto> Lineas { get; init; } = [];
    public decimal TotalCargos { get; init; }
    public decimal TotalPagos { get; init; }
    public decimal Saldo { get; init; }
    public decimal R3 { get; init; }
    public decimal SaldoVencido { get; init; }
}

/// <summary>Un memorándum emitido, para la lista de emitidos.</summary>
public sealed class MemorandumEmisionResumenDto
{
    public int Id { get; init; }
    public string Tipo { get; init; } = string.Empty;
    public int Anio { get; init; }
    public string Numero { get; init; } = string.Empty;
    public DateTime Fecha { get; init; }
    public string? Periodo { get; init; }
    public string? Criterio { get; init; }
    public int Cartas { get; init; }
    public decimal TotalSoles { get; init; }
    public decimal TotalDolares { get; init; }
    public string? Usuario { get; init; }
    /// <summary>Hora de Lima.</summary>
    public DateTime FechaEmision { get; init; }
}
