using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;

namespace LectorNfc.Nfc;

// Gestiona las claves usadas para autenticar sectores MIFARE Classic.
// Solo contiene claves por defecto publicas y bien conocidas. El usuario
// puede anadir las suyas en un archivo de texto para leer sus propias tarjetas.
public static class ClavesMifare
{
    // Claves por defecto publicas, documentadas abiertamente y usadas por
    // multitud de herramientas NFC. No pertenecen a ninguna tarjeta concreta
    // de transporte ni a ningun sistema de pago.
    public static readonly byte[][] Predeterminadas =
    {
        Convertir("FFFFFFFFFFFF"),
        Convertir("000000000000"),
        Convertir("A0A1A2A3A4A5"),
        Convertir("A1A2A3A4A5A6"),
        Convertir("B0B1B2B3B4B5"),
        Convertir("C0C1C2C3C4C5"),
        Convertir("D0D1D2D3D4D5"),
        Convertir("AABBCCDDEEFF"),
        Convertir("A0B0C0D0E0F0"),
        Convertir("A1B1C1D1E1F1"),
        Convertir("010203040506"),
        Convertir("112233445566"),
        Convertir("4D3A99C351DD"),
        Convertir("1A982C7E459A"),
        Convertir("D3F7D3F7D3F7"),
        Convertir("714C5C886E97"),
        Convertir("587EE5F9350F"),
        Convertir("A0478CC39091"),
        Convertir("533CB6C723F6"),
        Convertir("8FD0A4F256E9"),
        Convertir("123456789ABC"),
        Convertir("000000000001"),
        Convertir("222222222222"),
        Convertir("333333333333"),
        Convertir("444444444444"),
        Convertir("555555555555"),
        Convertir("666666666666"),
        Convertir("777777777777"),
        Convertir("888888888888"),
        Convertir("999999999999"),
    };

    // Ruta del archivo opcional de claves del usuario, dentro de la carpeta de la app.
    public const string NombreArchivoClaves = "claves.txt";

    // Lee claves adicionales de un archivo de texto (una clave hexadecimal de 12
    // digitos por linea). Permite al usuario aportar las claves de sus propias tarjetas.
    public static List<byte[]> CargarDesdeArchivo(string ruta)
    {
        var lista = new List<byte[]>();
        if (string.IsNullOrEmpty(ruta) || !File.Exists(ruta))
        {
            return lista;
        }

        foreach (var linea in File.ReadAllLines(ruta))
        {
            string limpia = linea.Trim().Replace(" ", "").Replace(":", "");
            if (limpia.Length == 12 && EsHexadecimal(limpia))
            {
                lista.Add(Convertir(limpia));
            }
        }
        return lista;
    }

    // Combina las claves por defecto con las aportadas por el usuario, sin repetir.
    public static List<byte[]> Combinar(IEnumerable<byte[]> adicionales)
    {
        var lista = new List<byte[]>();
        var vistas = new HashSet<string>();

        void Anadir(byte[] clave)
        {
            string texto = BitConverter.ToString(clave);
            if (vistas.Add(texto))
            {
                lista.Add(clave);
            }
        }

        foreach (var clave in Predeterminadas)
        {
            Anadir(clave);
        }
        foreach (var clave in adicionales)
        {
            if (clave.Length == 6)
            {
                Anadir(clave);
            }
        }
        return lista;
    }

    private static bool EsHexadecimal(string texto)
    {
        foreach (char c in texto)
        {
            if (!Uri.IsHexDigit(c))
            {
                return false;
            }
        }
        return true;
    }

    private static byte[] Convertir(string hex)
    {
        byte[] bytes = new byte[6];
        for (int i = 0; i < 6; i++)
        {
            bytes[i] = byte.Parse(hex.Substring(i * 2, 2), NumberStyles.HexNumber);
        }
        return bytes;
    }
}
