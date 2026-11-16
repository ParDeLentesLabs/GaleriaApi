namespace GaleriaApi.Domain.Services;

/// <summary>
/// Lo que se le exige al tipo de cambio del día antes de guardarlo o de usarlo en un cobro.
/// Son reglas de oficina, no de contabilidad: evitan el dedazo (3.9 escrito como 39) y que se
/// cargue un valor para un día que todavía no llegó.
/// </summary>
public static class ReglasTipoCambioDia
{
    /// <summary>Cuatro decimales, como lo publica SUNAT.</summary>
    public const int Decimales = 4;

    /// <summary>Por debajo de esto sería un error de tecleo, no un tipo de cambio.</summary>
    public const decimal Minimo = 0.5m;

    /// <summary>El sol nunca estuvo ni cerca: 20 deja margen de sobra y ataja el 39 por 3.9.</summary>
    public const decimal Maximo = 20m;

    public static decimal Redondear(decimal valor) => Math.Round(valor, Decimales, MidpointRounding.AwayFromZero);

    /// <summary>Devuelve el valor listo para guardar o el motivo por el que no se puede.</summary>
    public static (bool Valido, string? Error, decimal Valor) Validar(decimal valor, DateTime fecha, DateTime hoy)
    {
        if (valor <= 0)
            return (false, "Escribe el tipo de cambio del día: tiene que ser mayor que cero.", 0m);

        if (valor < Minimo || valor > Maximo)
            return (false, $"El tipo de cambio debe estar entre {Minimo:0.##} y {Maximo:0.##} soles por dólar.", 0m);

        if (fecha.Date > hoy.Date)
            return (false, "No se puede cargar el tipo de cambio de un día que todavía no llegó.", 0m);

        return (true, null, Redondear(valor));
    }

    /// <summary>Módulo «Tipo de Cambio»: además del valor del día maneja el de SUNAT de los impuestos.</summary>
    public const int ModuloTipoCambio = 19;

    /// <summary>
    /// Corregir el valor del día, o cargar el de otro día, es de quien tiene el módulo Tipo de
    /// Cambio. Quien solo cobra o registra egresos puede cargar el de hoy, una vez: sin él no
    /// puede trabajar en dólares, y darle el módulo entero le dejaría tocar el de SUNAT.
    /// </summary>
    public static bool PuedeCorregir(bool superAdmin, IReadOnlySet<int> modulos) =>
        superAdmin || modulos.Contains(ModuloTipoCambio);

    /// <summary>Sin permiso para corregir, solo se carga el de hoy.</summary>
    public static string? MotivoParaNoCargar(bool puedeCorregir, DateTime fecha, DateTime hoy) =>
        puedeCorregir || fecha.Date == hoy.Date
            ? null
            : "Solo se puede cargar el tipo de cambio de hoy. El de otro día lo carga quien tiene acceso a Tipo de Cambio.";

    /// <summary>Lo que se responde cuando alguien sin permiso para corregir encuentra el de hoy ya cargado.</summary>
    public const string YaCargadoSinPermiso =
        "El tipo de cambio de hoy ya está cargado. Corregirlo lo hace quien tiene acceso a Tipo de Cambio: pídeselo a la administración.";

    /// <summary>
    /// Qué tipo de cambio lleva un egreso en dólares. Nuevo, o si cambia de día o pasa a dólares:
    /// el vigente de su fecha. Si solo se corrige otro dato conserva el que ya tenía, igual que un
    /// recibo, aunque después se haya corregido el valor de ese día.
    /// </summary>
    public static bool EgresoConservaTipoCambio(
        bool esNuevo, string? monedaAnterior, DateTime? fechaAnterior, string monedaNueva, DateTime fechaNueva) =>
        !esNuevo
        && Monedas.EsDolares(monedaNueva)
        && Monedas.EsDolares(monedaAnterior)
        && fechaAnterior?.Date == fechaNueva.Date;

    /// <summary>Al céntimo, como se guarda cualquier importe.</summary>
    public static decimal Redondear2(decimal valor) => Math.Round(valor, 2, MidpointRounding.AwayFromZero);

    /// <summary>Equivalente en soles de un importe en dólares, redondeado al céntimo.</summary>
    public static decimal ConvertirASoles(decimal dolares, decimal tipoCambio) => Redondear2(dolares * tipoCambio);

    /// <summary>
    /// Si los soles que dice haber recibido un cobro en dólares salen de su tipo de cambio. Se admite el redondeo de la
    /// pantalla cuando se escriben los soles y ella calcula los dólares (S/ 100 a 3,45 = US$ 28,99, que son S/ 100,02):
    /// medio centavo de dólar por el tipo de cambio, más medio céntimo. Devuelve el motivo para el usuario, o null.
    /// </summary>
    public static string? MotivoSolesQueNoCorresponden(decimal dolares, decimal tipoCambio, decimal soles)
    {
        if (tipoCambio <= 0 || dolares <= 0 || soles <= 0) return null;

        var esperado = dolares * tipoCambio;
        var holgura = 0.005m * tipoCambio + 0.005m;
        return Math.Abs(soles - esperado) <= holgura
            ? null
            : $"Los soles recibidos (S/ {soles:N2}) no corresponden a US$ {dolares:N2} con el tipo de cambio del día " +
              $"({tipoCambio:0.0000}): son S/ {Redondear2(esperado):N2}. Vuelva a calcular los soles con ese tipo de cambio.";
    }
}
