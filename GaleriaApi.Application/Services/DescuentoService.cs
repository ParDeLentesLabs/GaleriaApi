using GaleriaApi.Application.Dtos;
using GaleriaApi.Application.Interfaces;
using GaleriaApi.Domain.Entities;
using GaleriaApi.Domain.Interfaces.Repositories;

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

    public async Task<int> CrearAsync(int empresaId, SaveDescuentoDto dto, CancellationToken ct = default)
    {
        ValidarTienda(dto.Tienda);
        var entity = ToEntity(dto, empresaId);
        return await _repo.CrearAsync(entity, ct);
    }

    public async Task ActualizarAsync(int id, int empresaId, SaveDescuentoDto dto, CancellationToken ct = default)
    {
        ValidarTienda(dto.Tienda);
        var entity = ToEntity(dto, empresaId);
        entity.DescuentoId = id;
        await _repo.ActualizarAsync(entity, ct);
    }

    public Task EliminarAsync(int id, int empresaId, CancellationToken ct = default)
        => _repo.EliminarAsync(id, empresaId, ct);

    public async Task<IReadOnlyList<DescuentoCalculadoDto>> CalcularAsync(
        int empresaId, int mes, int anno, CancellationToken ct = default)
    {
        var filas = await _repo.CalcularProRataAsync(empresaId, mes, anno, ct);

        int diasMes = DateTime.DaysInMonth(anno, mes);

        return filas.Select(f =>
        {
            int diasAnticipados = f.FechaInicio.Day - 1;
            decimal totalMensual  = f.MontoMant + f.MontoArb;
            decimal totalDescuento = totalMensual > 0 && diasMes > 0
                ? Math.Round(diasAnticipados * totalMensual / diasMes, 2)
                : 0m;

            decimal descMant = totalMensual > 0
                ? Math.Round(totalDescuento * f.MontoMant / totalMensual, 2)
                : 0m;
            decimal descArb  = totalDescuento - descMant;

            return new DescuentoCalculadoDto
            {
                Tienda          = f.Tienda,
                Reg             = f.Reg,
                Inquilino       = f.Inquilino,
                FechaInicio     = f.FechaInicio.ToString("yyyy-MM-dd"),
                DiasAnticipados = diasAnticipados,
                DiasMes         = diasMes,
                MontoMant       = f.MontoMant,
                MontoArb        = f.MontoArb,
                TotalMensual    = totalMensual,
                DescuentoMant   = descMant,
                DescuentoArb    = descArb,
                TotalDescuento  = totalDescuento,
                PagoNeto        = totalMensual - totalDescuento,
            };
        }).ToList();
    }

    public async Task<int> GrabarAsync(int empresaId, GrabarDescuentosDto dto, CancellationToken ct = default)
    {
        if (dto.Filas.Count == 0)
            throw new ArgumentException("No hay filas para grabar.");

        var entidades = dto.Filas.Select(f => new Domain.Entities.Descuento
        {
            EmpresaId     = empresaId,
            Tienda        = f.Tienda.Trim().ToUpper(),
            Reg           = f.Reg,
            Inquilino     = f.Inquilino?.Trim(),
            FechaInicio   = string.IsNullOrWhiteSpace(f.FechaInicio) ? null : DateTime.Parse(f.FechaInicio),
            DescuentoMant = f.DescuentoMant,
            DescuentoArb  = f.DescuentoArb,
            PagoMensual   = f.TotalMensual,
            TotalMensual  = f.PagoNeto,
            Activo        = true,
        }).ToList();

        return await _repo.GrabarLoteProRataAsync(empresaId, entidades, ct);
    }

    private static void ValidarTienda(string tienda)
    {
        if (string.IsNullOrWhiteSpace(tienda))
            throw new ArgumentException("La tienda es requerida.");
    }

    private static Descuento ToEntity(SaveDescuentoDto dto, int empresaId) => new()
    {
        EmpresaId     = empresaId,
        Tienda        = dto.Tienda.Trim().ToUpper(),
        Reg           = dto.Reg,
        Inquilino     = dto.Inquilino?.Trim(),
        FechaInicio   = string.IsNullOrWhiteSpace(dto.FechaInicio) ? null : DateTime.Parse(dto.FechaInicio),
        DescuentoMant = dto.DescuentoMant,
        DescuentoArb  = dto.DescuentoArb,
        PagoMensual   = dto.PagoMensual,
        TotalMensual  = dto.TotalMensual,
        Activo        = dto.Activo,
    };

    private static DescuentoDto ToDto(Descuento e) => new()
    {
        Id            = e.DescuentoId,
        Tienda        = e.Tienda,
        Reg           = e.Reg,
        Inquilino     = e.Inquilino,
        FechaInicio   = e.FechaInicio?.ToString("yyyy-MM-dd"),
        DescuentoMant = e.DescuentoMant,
        DescuentoArb  = e.DescuentoArb,
        Total         = e.DescuentoMant + e.DescuentoArb,
        PagoMensual   = e.PagoMensual,
        TotalMensual  = e.TotalMensual,
        Activo        = e.Activo,
    };
}
