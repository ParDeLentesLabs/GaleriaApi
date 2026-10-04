namespace GaleriaApi.Application.Utilities;

/// <summary>Convierte un número decimal a su representación en letras en español (equivalente a LETRA.PRG de FoxPro).</summary>
public static class NumeroALetras
{
    private static readonly string[] Unidades =
        ["", "Uno", "Dos", "Tres", "Cuatro", "Cinco", "Seis", "Siete", "Ocho", "Nueve",
         "Diez", "Once", "Doce", "Trece", "Catorce", "Quince",
         "Dieciséis", "Diecisiete", "Dieciocho", "Diecinueve"];

    // 21 a 29 se escriben en una palabra («Veintidós», no «Veinte y Dos»: N-09 del 369).
    private static readonly string[] Veinti =
        ["Veinte", "Veintiuno", "Veintidós", "Veintitrés", "Veinticuatro", "Veinticinco",
         "Veintiséis", "Veintisiete", "Veintiocho", "Veintinueve"];

    private static readonly string[] Decenas =
        ["", "Diez", "Veinte", "Treinta", "Cuarenta", "Cincuenta",
         "Sesenta", "Setenta", "Ochenta", "Noventa"];

    private static readonly string[] Centenas =
        ["", "Ciento", "Doscientos", "Trescientos", "Cuatrocientos", "Quinientos",
         "Seiscientos", "Setecientos", "Ochocientos", "Novecientos"];

    public static string Convertir(decimal numero, string moneda = "S/.")
    {
        // Primero al céntimo, como se guarda el monto, y después se separa: con 10,995 los céntimos sueltos (99,5) se
        // redondeaban a 100 y salía «Diez y 100/100» (B-19 del CODIGO 123).
        numero = Math.Round(numero, 2, MidpointRounding.AwayFromZero);
        if (numero <= 0m) return $"Cero y 00/100 {MonedaNombre(moneda)}";

        long entero = (long)Math.Floor(numero);
        int centavos = (int)((numero - entero) * 100);

        if (entero > 999_999) return $"{numero:N2} {MonedaNombre(moneda)}";

        string letras = entero == 0 ? "Cero" : ConvertirEntero(entero);
        string centParte = centavos > 0
            ? $"y {centavos:D2}/100"
            : "y 00/100";

        return $"{letras} {centParte} {MonedaNombre(moneda)}";
    }

    private static string ConvertirEntero(long n)
    {
        if (n == 0) return "";
        if (n < 20) return Unidades[n];
        if (n < 30) return Veinti[n - 20];
        if (n < 100)
        {
            string dec = Decenas[n / 10];
            long resto = n % 10;
            return resto == 0 ? dec : $"{dec} y {Unidades[resto]}";
        }
        if (n == 100) return "Cien";
        if (n < 1000)
        {
            string cen = Centenas[n / 100];
            long resto = n % 100;
            return resto == 0 ? cen : $"{cen} {ConvertirEntero(resto)}";
        }
        if (n < 2000)
        {
            long resto = n % 1000;
            return resto == 0 ? "Mil" : $"Mil {ConvertirEntero(resto)}";
        }
        if (n < 1_000_000)
        {
            long miles = n / 1000;
            long resto = n % 1000;
            string milesStr = $"{ConvertirEntero(miles)} Mil";
            return resto == 0 ? milesStr : $"{milesStr} {ConvertirEntero(resto)}";
        }
        return n.ToString();
    }

    private static string MonedaNombre(string moneda)
        => moneda.Contains("US", StringComparison.OrdinalIgnoreCase) || moneda.Contains("$")
            ? "Dólares Americanos"
            : "Soles";
}
