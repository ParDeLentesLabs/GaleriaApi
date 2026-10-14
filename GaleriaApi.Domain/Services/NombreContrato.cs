namespace GaleriaApi.Domain.Services;

/// <summary>
/// El nombre con que queda un contrato en el padrón (<c>dbo.Padron.Nombre</c>, obligatorio en la base): el de quien alquila,
/// su razón social. No sale del nombre del local, que es otra cosa (opcional, de la tienda). Si no se escribe uno, se toma el
/// del inquilino elegido; sin nombre y sin inquilino no hay a quién poner el contrato.
/// </summary>
public static class NombreContrato
{
    /// <summary>El largo de la columna <c>dbo.Padron.Nombre</c> (nvarchar(100)).</summary>
    public const int Largo = 100;

    public static string Resolver(string? nombre, string? nombreInquilino)
    {
        var escrito = (nombre ?? string.Empty).Trim();
        if (escrito.Length > 0)
        {
            return escrito;
        }

        var delInquilino = (nombreInquilino ?? string.Empty).Trim();
        if (delInquilino.Length > 0)
        {
            return delInquilino.Length > Largo ? delInquilino[..Largo] : delInquilino;
        }

        throw new ArgumentException("Indique el nombre o la razón social, o elija un inquilino de la lista.");
    }
}
