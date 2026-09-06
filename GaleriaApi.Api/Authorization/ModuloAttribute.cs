namespace GaleriaApi.Api.Authorization;

/// <summary>
/// Modulo del que depende un controlador o una accion. El usuario necesita tenerlo
/// asignado en la matriz de su rol; si se indican varios, le basta con uno.
/// </summary>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method, AllowMultiple = false)]
public sealed class ModuloAttribute : Attribute
{
    public ModuloAttribute(params int[] moduloIds) => ModuloIds = moduloIds;

    public int[] ModuloIds { get; }
}

/// <summary>
/// Fuera del control por modulos. Solo para lo que necesita cualquiera para poder
/// trabajar: iniciar sesion y utilidades sin datos de negocio.
/// </summary>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method, AllowMultiple = false)]
public sealed class AccesoLibreAttribute : Attribute;

/// <summary>
/// Datos de apoyo que cualquier pantalla necesita leer (pisos, tipo de cambio, el
/// padron para elegir una tienda...). Las consultas quedan abiertas dentro de las
/// galerias del usuario; para modificarlos si hace falta tener el modulo.
/// </summary>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method, AllowMultiple = false)]
public sealed class LecturaLibreAttribute : Attribute;
