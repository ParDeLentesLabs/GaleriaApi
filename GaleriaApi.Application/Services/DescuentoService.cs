using GaleriaApi.Application.Dtos;
using GaleriaApi.Application.Interfaces;
using GaleriaApi.Domain.Entities;
using GaleriaApi.Domain.Interfaces.Repositories;
using GaleriaApi.Domain.Services;

namespace GaleriaApi.Application.Services;

public sealed class DescuentoService : IDescuentoService
{
    private readonly IDescuentoRepository _repo;
    public DescuentoService(IDescuentoRepository repo) => _repo = repo;

    public async Task<IReadOnlyList<DescuentoDto>> ListarAsync(int empresaId, CancellationToken ct = default)
    {
        var items = await _repo.ListarPorEmpresaAsync(empresaId, ct);
        return items.Select(ToDto).ToList();
    }

    public async Task<IReadOnlyList<DescuentoCalculadoDto>> CalcularAsync(
        int empresaId, int mes, int anno, CancellationToken ct = default)
    {
        var filas = await _repo.CalcularProRataAsync(empresaId, mes, anno, ct);
        return filas.Select(Calcular).ToList();
    }

    private static DescuentoCalculadoDto Calcular(DescuentoProRataFila f)
    {
        var inicio = f.FechaInicio;
        var periodo = DescuentoInicioContrato.PeriodoDe(inicio);
        var delMes = f.Cuotas.Where(c => c.Periodo == periodo).ToList();

        var mantenimiento = DescuentoInicioContrato.MantenimientoDelMes(f.Cuotas, inicio);
        var sugerido = DescuentoInicioContrato.Sugerido(mantenimiento, inicio);
        var aplicado = f.Registrado is { Aplicado: true };
        var estado = DescuentoInicioContrato.Estado(f.Cuotas, inicio, sugerido, aplicado);

        // Destino: la cuota que ya recibió el descuento o la que lo recibiría.
        CuotaDescontable? destino = null;
        if (aplicado && f.Registrado!.Cuotas.Count > 0)
            destino = f.Cuotas.FirstOrDefault(c => c.CuotaId == f.Registrado.Cuotas[0].CuotaId);
        else if (!aplicado)
            destino = DescuentoInicioContrato.Destino(f.Cuotas, inicio, sugerido);

        // Una cuota sin pagos no puede quedar en cero; con pagos puede saldarse.
        var maximo = 0m;
        if (!aplicado && destino is not null)
            maximo = Math.Min(mantenimiento, destino.Pagado > 0 ? destino.Saldo : destino.Saldo - 0.01m);

        return new DescuentoCalculadoDto
        {
            PadronId          = f.PadronId,
            Tienda            = f.Tienda,
            Reg               = f.Reg,
            Inquilino         = f.Inquilino,
            Piso              = f.Piso,
            FechaInicio       = inicio.ToString("yyyy-MM-dd"),
            EsRenovacion      = f.EsRenovacion,
            DiasSinOcupar     = DescuentoInicioContrato.DiasSinOcupar(inicio),
            DiasMes           = DateTime.DaysInMonth(inicio.Year, inicio.Month),
            Mantenimiento     = mantenimiento,
            PagadoMes         = delMes.Sum(c => c.Pagado),
            MesCancelado      = delMes.Count > 0 && delMes.All(c => c.Cancelada),
            Sugerido          = sugerido,
            Estado            = estado switch
            {
                EstadoDescuentoInicio.Aplicado          => "APLICADO",
                EstadoDescuentoInicio.SinMantenimiento  => "SIN_MANTENIMIENTO",
                EstadoDescuentoInicio.SinDeudaPendiente => "SIN_DEUDA_PENDIENTE",
                _                                       => "POR_APLICAR",
            },
            CuotaDestinoId    = destino?.CuotaId,
            MesDestino        = destino?.Mes,
            AnnoDestino       = destino?.Anno,
            SaldoDestino      = destino?.Saldo,
            MaximoDescuento   = Math.Max(0m, maximo),
            DescuentoId       = f.Registrado?.DescuentoId,
            DescuentoAplicado = aplicado ? f.Registrado!.Cuotas.Sum(c => c.Descuento) : 0m,
            FechaAplicacion   = aplicado ? Utc(f.Registrado!.FechaAplicacion) : null,
            UsuarioAplicacion = aplicado ? f.Registrado!.Usuario : null,
        };
    }

    public async Task<IReadOnlyList<DescuentoAplicadoDto>> AplicarAsync(
        int empresaId, AplicarDescuentosDto dto, string usuario, CancellationToken ct = default)
    {
        if (dto.Filas.Count == 0)
            throw new ArgumentException("Seleccione al menos un contrato.");
        if (dto.Mes is < 1 or > 12)
            throw new ArgumentException("Mes debe estar entre 1 y 12.");
        if (dto.Anno is < 2000 or > 2100)
            throw new ArgumentException("Año inválido.");

        var repetidos = dto.Filas.GroupBy(f => f.Reg).Where(g => g.Count() > 1).Select(g => g.Key).ToList();
        if (repetidos.Count > 0)
            throw new ArgumentException($"El contrato {repetidos[0]} está repetido.");

        foreach (var f in dto.Filas)
        {
            if (f.Descuento <= 0)
                throw new ArgumentException($"El descuento del contrato {f.Reg} debe ser mayor que cero.");
            if (decimal.Round(f.Descuento, 2) != f.Descuento)
                throw new ArgumentException($"El descuento del contrato {f.Reg} admite como máximo dos decimales.");
        }

        var aplicados = await _repo.AplicarAsync(
            empresaId, dto.Mes, dto.Anno,
            dto.Filas.Select(f => new DescuentoSolicitud(f.Reg, f.Descuento)).ToList(),
            usuario, ct);

        return aplicados.Select(a => new DescuentoAplicadoDto
        {
            DescuentoId  = a.DescuentoId,
            Tienda       = a.Tienda,
            Reg          = a.Reg,
            Descuento    = a.Descuento,
            Mes          = a.Mes,
            Anno         = a.Anno,
            MontoAntes   = a.MontoAntes,
            MontoNuevo   = a.MontoNuevo,
            CuotaSaldada = a.CuotaSaldada,
        }).ToList();
    }

    public async Task<DescuentoQuitadoDto?> QuitarAsync(
        int empresaId, int descuentoId, string usuario, CancellationToken ct = default)
    {
        var quitado = await _repo.QuitarAsync(empresaId, descuentoId, usuario, ct);
        return quitado is null ? null : new DescuentoQuitadoDto
        {
            DescuentoId = quitado.DescuentoId,
            Tienda      = quitado.Tienda,
            Reg         = quitado.Reg,
            Restituido  = quitado.Restituido,
        };
    }

    /// <summary>La fecha se guarda en UTC: con la «Z» el navegador la muestra en hora local.</summary>
    private static string? Utc(DateTime? fecha) =>
        fecha is null ? null : fecha.Value.ToString("yyyy-MM-ddTHH:mm:ss") + "Z";

    private static DescuentoDto ToDto(Descuento e) => new()
    {
        Id              = e.DescuentoId,
        Tienda          = e.Tienda,
        Reg             = e.Reg,
        Inquilino       = e.Inquilino,
        FechaInicio     = e.FechaInicio?.ToString("yyyy-MM-dd"),
        DescuentoMant   = e.DescuentoMant,
        DescuentoArb    = e.DescuentoArb,
        Total           = e.DescuentoMant + e.DescuentoArb,
        PagoMensual     = e.PagoMensual,
        TotalMensual    = e.TotalMensual,
        Activo          = e.Activo,
        Aplicado        = e.Aplicado,
        Mes             = e.Mes,
        Anno            = e.Anno,
        FechaAplicacion = Utc(e.FechaAplicacion),
        Usuario         = e.Usuario,
    };
}
