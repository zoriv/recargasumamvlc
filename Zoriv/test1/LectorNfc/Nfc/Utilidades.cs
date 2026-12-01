using System;

namespace LectorNfc.Nfc;

// Funciones auxiliares compartidas por el resto de clases.
public static class Utilidades
{
    // Convierte una secuencia de bytes en una cadena hexadecimal legible.
    public static string BytesAHex(byte[]? datos)
    {
        if (datos == null || datos.Length == 0)
        {
            return "(vacio)";
        }
        return BitConverter.ToString(datos).Replace("-", " ");
    }
}
