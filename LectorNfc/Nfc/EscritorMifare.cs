using System;
using System.Text;
using Android.Nfc;
using Android.Nfc.Tech;

namespace LectorNfc.Nfc;

// Reune la logica de escritura. Por seguridad solo escribe en tarjetas en blanco
// (clave de fabrica) y nunca modifica el bloque 0 ni los bloques de claves.
public static class EscritorMifare
{
    // Escribe el texto indicado en el primer bloque de datos del sector 1.
    // Devuelve un mensaje describiendo el resultado de la operacion.
    public static string Escribir(Tag tag, string texto)
    {
        var mifare = MifareClassic.Get(tag);
        if (mifare == null)
        {
            return "La tarjeta no es MIFARE Classic. No se puede escribir.";
        }

        try
        {
            mifare.Connect();

            // Usamos el sector 1 (el sector 0 contiene datos de fabricante).
            const int sector = 1;
            byte[] claveFabrica = { 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF };

            bool autenticado = mifare.AuthenticateSectorWithKeyA(sector, claveFabrica);
            if (!autenticado)
            {
                return "No se pudo autenticar con la clave por defecto. "
                     + "Esto indica que la tarjeta no esta en blanco; no se escribe nada.";
            }

            int primerBloque = mifare.SectorToBlock(sector);

            // Proteccion: nunca escribir en el bloque 0 ni en el bloque de claves.
            if (primerBloque == 0 || EsBloqueDeClaves(primerBloque))
            {
                return "Bloque no permitido para escritura. Operacion cancelada.";
            }

            byte[] datos = TextoABloque(texto);
            mifare.WriteBlock(primerBloque, datos);

            return "Escritura correcta en el bloque " + primerBloque + "." + "\n"
                 + "Contenido: " + Utilidades.BytesAHex(datos) + "\n"
                 + "Texto: " + texto;
        }
        catch (Exception ex)
        {
            return "Error al escribir: " + ex.Message;
        }
        finally
        {
            try { mifare.Close(); } catch (Exception) { }
        }
    }

    // En una tarjeta de 1K, los bloques de claves (trailer) son el 3, 7, 11, ...
    private static bool EsBloqueDeClaves(int numeroBloque)
    {
        return numeroBloque % 4 == 3;
    }

    // Convierte el texto a un bloque de exactamente 16 bytes (recorta o rellena).
    private static byte[] TextoABloque(string texto)
    {
        byte[] bloque = new byte[16];
        byte[] origen = Encoding.UTF8.GetBytes(texto ?? string.Empty);
        int longitud = Math.Min(origen.Length, 16);
        Array.Copy(origen, bloque, longitud);
        return bloque;
    }
}
