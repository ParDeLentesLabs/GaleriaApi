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

    /// <summary>Al céntimo, como se guarda cualquier importe.</summary>
    public static decimal Redondear2(decimal valor) => Math.Round(valor, 2, MidpointRounding.AwayFromZero);

    /// <summary>Equivalente en soles de un importe en dólares, redondeado al céntimo.</summary>
    public static decimal ConvertirASoles(decimal dolares, decimal tipoCambio) => Redondear2(dolares * tipoCambio);
}
