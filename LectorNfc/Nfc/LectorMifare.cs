using System;
using System.Collections.Generic;
using System.Text;
using Android.Nfc;
using Android.Nfc.Tech;

namespace LectorNfc.Nfc;

// Reune toda la logica de lectura de tarjetas NFC: informacion general,
// datos NFC-A, MIFARE Classic, MIFARE Ultralight y mensajes NDEF.
public static class LectorMifare
{
    // Genera un informe de texto completo con todo lo que se puede leer de la tarjeta.
    public static string LeerTarjeta(Tag tag, IReadOnlyList<byte[]> claves)
    {
        var texto = new StringBuilder();

        byte[] identificador = tag.GetId() ?? Array.Empty<byte>();
        texto.AppendLine("=== INFORMACION GENERAL ===");
        texto.AppendLine("UID: " + Utilidades.BytesAHex(identificador));
        texto.AppendLine("Longitud UID: " + identificador.Length + " bytes");

        string[] tecnologias = tag.GetTechList() ?? Array.Empty<string>();
        texto.AppendLine("Tecnologias:");
        foreach (var tecnologia in tecnologias)
        {
            texto.AppendLine("  - " + tecnologia);
        }
        texto.AppendLine("Claves en uso: " + claves.Count);
        texto.AppendLine();

        LeerDatosNfcA(tag, texto);
        LeerMifareClassic(tag, texto, claves);
        LeerMifareUltralight(tag, texto);
        LeerNdef(tag, texto);

        return texto.ToString();
    }

    // Muestra los datos de bajo nivel NFC-A (ATQA y SAK) si estan disponibles.
    private static void LeerDatosNfcA(Tag tag, StringBuilder texto)
    {
        var nfca = NfcA.Get(tag);
        if (nfca == null)
        {
            return;
        }

        texto.AppendLine("=== NFC-A ===");
        texto.AppendLine("ATQA: " + Utilidades.BytesAHex(nfca.GetAtqa()));
        texto.AppendLine("SAK: 0x" + nfca.Sak.ToString("X2"));
        texto.AppendLine();
    }

    // Lee el contenido de una tarjeta MIFARE Classic probando todas las claves
    // disponibles tanto con la clave A como con la clave B.
    private static void LeerMifareClassic(Tag tag, StringBuilder texto, IReadOnlyList<byte[]> claves)
    {
        var mifare = MifareClassic.Get(tag);
        if (mifare == null)
        {
            return;
        }

        texto.AppendLine("=== MIFARE CLASSIC ===");
        try
        {
            mifare.Connect();
            texto.AppendLine("Tamano: " + mifare.Size + " bytes");
            texto.AppendLine("Sectores: " + mifare.SectorCount);
            texto.AppendLine("Bloques: " + mifare.BlockCount);
            texto.AppendLine();

            int sectoresAbiertos = 0;

            for (int sector = 0; sector < mifare.SectorCount; sector++)
            {
                byte[]? claveA = BuscarClave(mifare, sector, claves, usarClaveA: true);
                byte[]? claveB = claveA == null ? BuscarClave(mifare, sector, claves, usarClaveA: false) : null;

                byte[]? claveValida = claveA ?? claveB;
                string tipoClave = claveA != null ? "A" : "B";

                if (claveValida == null)
                {
                    texto.AppendLine("Sector " + sector + ": no se pudo autenticar con las claves disponibles.");
                    continue;
                }

                sectoresAbiertos++;
                texto.AppendLine("Sector " + sector + " (clave " + tipoClave + " " + Utilidades.BytesAHex(claveValida) + "):");
                int primerBloque = mifare.SectorToBlock(sector);
                int bloquesEnSector = mifare.GetBlockCountInSector(sector);

                for (int i = 0; i < bloquesEnSector; i++)
                {
                    int numeroBloque = primerBloque + i;
                    try
                    {
                        byte[]? datos = mifare.ReadBlock(numeroBloque);
                        texto.AppendLine("  Bloque " + numeroBloque + ": " + Utilidades.BytesAHex(datos));
                    }
                    catch (Exception)
                    {
                        texto.AppendLine("  Bloque " + numeroBloque + ": no se pudo leer.");
                    }
                }
                texto.AppendLine();
            }

            texto.AppendLine("Sectores abiertos: " + sectoresAbiertos + " de " + mifare.SectorCount);
            texto.AppendLine();
        }
        catch (Exception ex)
        {
            texto.AppendLine("Error al leer MIFARE Classic: " + ex.Message);
        }
        finally
        {
            try { mifare.Close(); } catch (Exception) { }
        }
    }

    // Lee el contenido de una tarjeta MIFARE Ultralight pagina a pagina.
    private static void LeerMifareUltralight(Tag tag, StringBuilder texto)
    {
        var ultralight = MifareUltralight.Get(tag);
        if (ultralight == null)
        {
            return;
        }

        texto.AppendLine("=== MIFARE ULTRALIGHT ===");
        try
        {
            ultralight.Connect();

            // Cada lectura devuelve 4 paginas (16 bytes).
            for (int pagina = 0; pagina < 16; pagina += 4)
            {
                try
                {
                    byte[]? datos = ultralight.ReadPages(pagina);
                    if (datos == null)
                    {
                        break;
                    }

                    for (int i = 0; i < 4; i++)
                    {
                        int inicio = i * 4;
                        if (inicio + 4 <= datos.Length)
                        {
                            byte[] pag = new byte[4];
                            Array.Copy(datos, inicio, pag, 0, 4);
                            texto.AppendLine("  Pagina " + (pagina + i) + ": " + Utilidades.BytesAHex(pag));
                        }
                    }
                }
                catch (Exception)
                {
                    break;
                }
            }
            texto.AppendLine();
        }
        catch (Exception ex)
        {
            texto.AppendLine("Error al leer Ultralight: " + ex.Message);
        }
        finally
        {
            try { ultralight.Close(); } catch (Exception) { }
        }
    }

    // Lee los mensajes NDEF (texto y URL) de una tarjeta compatible.
    private static void LeerNdef(Tag tag, StringBuilder texto)
    {
        var ndef = Ndef.Get(tag);
        if (ndef == null)
        {
            return;
        }

        texto.AppendLine("=== NDEF ===");
        texto.AppendLine("Capacidad maxima: " + ndef.MaxSize + " bytes");
        texto.AppendLine("Escribible: " + (ndef.IsWritable ? "si" : "no"));

        var mensaje = ndef.CachedNdefMessage;
        if (mensaje == null)
        {
            texto.AppendLine("La tarjeta no contiene datos NDEF.");
            texto.AppendLine();
            return;
        }

        var registros = mensaje.GetRecords();
        if (registros == null || registros.Length == 0)
        {
            texto.AppendLine("Mensaje NDEF vacio.");
            texto.AppendLine();
            return;
        }

        int numero = 1;
        foreach (var registro in registros)
        {
            byte[]? carga = registro.GetPayload();
            texto.AppendLine("Registro " + numero + ":");
            texto.AppendLine("  Contenido: " + InterpretarRegistroNdef(carga));
            numero++;
        }
        texto.AppendLine();
    }

    // Intenta interpretar un registro NDEF como texto o como URL legible.
    private static string InterpretarRegistroNdef(byte[]? carga)
    {
        if (carga == null || carga.Length == 0)
        {
            return "(vacio)";
        }

        try
        {
            int longitudIdioma = carga[0] & 0x3F;
            if (carga.Length > longitudIdioma + 1)
            {
                string posibleTexto = Encoding.UTF8.GetString(carga, longitudIdioma + 1, carga.Length - longitudIdioma - 1);
                if (EsTextoLegible(posibleTexto))
                {
                    return posibleTexto;
                }
            }
        }
        catch (Exception)
        {
            // Si falla, se muestra en hexadecimal.
        }

        return Utilidades.BytesAHex(carga);
    }

    private static bool EsTextoLegible(string texto)
    {
        foreach (char c in texto)
        {
            if (char.IsControl(c) && c != '\n' && c != '\r' && c != '\t')
            {
                return false;
            }
        }
        return texto.Length > 0;
    }

    // Intenta autenticar un sector con cada clave disponible y devuelve la que funcione.
    private static byte[]? BuscarClave(MifareClassic mifare, int sector, IReadOnlyList<byte[]> claves, bool usarClaveA)
    {
        foreach (var clave in claves)
        {
            try
            {
                bool valida = usarClaveA
                    ? mifare.AuthenticateSectorWithKeyA(sector, clave)
                    : mifare.AuthenticateSectorWithKeyB(sector, clave);
                if (valida)
                {
                    return clave;
                }
            }
            catch (Exception)
            {
                // Se ignora y se prueba la siguiente clave.
            }
        }
        return null;
    }
}
