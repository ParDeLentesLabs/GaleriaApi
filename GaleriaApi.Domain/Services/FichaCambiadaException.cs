namespace GaleriaApi.Domain.Services;

/// <summary>
/// S-32 (auditoría multi-galería del 09/12/2026): dos personas editan la misma ficha (contrato, inquilino, tienda o piso) y la
/// segunda guarda sobre lo que la primera ya cambió. Cada ficha trae su versión (la <c>rowversion</c> de la fila) al leerse;
/// si al guardar ya no es la misma, no se pisa nada y la API responde 409 <see cref="Codigo"/> para que la pantalla recargue.
/// No hereda de <see cref="InvalidOperationException"/> a propósito: los controladores la convierten en 400 y esto es un 409.
/// </summary>
public sealed class FichaCambiadaException(string ficha)
    : Exception($"Mientras usted editaba {ficha}, otra persona guardó cambios. Lo suyo no se guardó: recargue para ver lo último y vuelva a hacer su cambio.")
{
    public const string Codigo = "FICHA_CAMBIADA";
}
