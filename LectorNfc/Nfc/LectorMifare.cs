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
    // Lee la tarjeta y devuelve un resumen corto y el informe completo.
    public static ResultadoLectura LeerTarjeta(Tag tag, IReadOnlyList<byte[]> claves)
    {
        var texto = new StringBuilder();

        byte[] identificador = tag.GetId() ?? Array.Empty<byte>();
        string uid = Utilidades.BytesAHex(identificador);
        string tipo = DeterminarTipo(tag);

        texto.AppendLine("=== INFORMACION GENERAL ===");
        texto.AppendLine("UID: " + uid);
        texto.AppendLine("Tipo: " + tipo);
        texto.AppendLine("Longitud UID: " + identificador.Length + " bytes");

        string[] tecnologias = tag.GetTechList() ?? Array.Empty<string>();
        texto.AppendLine("Tecnologias:");
        foreach (var tecnologia in tecnologias)
        {
            texto.AppendLine("  - " + tecnologia);
        }
        texto.AppendLine("Claves en uso: " + claves.Count);
        texto.AppendLine();

        var valores = new List<ValorDetectado>();

        LeerDatosNfcA(tag, texto);
        LeerMifareClassic(tag, texto, claves, valores, out int abiertos, out int total);
        LeerMifareUltralight(tag, texto);
        LeerNdef(tag, texto);

        string viajes = ResumirValores(valores, texto);

        var resumen = new StringBuilder();
        resumen.AppendLine("UID: " + uid);
        resumen.AppendLine("Tipo: " + tipo);
        if (total > 0)
        {
            resumen.AppendLine("Sectores abiertos: " + abiertos + " de " + total);
        }
        if (!string.IsNullOrEmpty(viajes))
        {
            resumen.AppendLine(viajes);
        }
        resumen.Append("Claves probadas: " + claves.Count);

        return new ResultadoLectura
        {
            Tipo = tipo,
            Resumen = resumen.ToString(),
            Informe = texto.ToString(),
            Viajes = viajes,
        };
    }

    // Representa un contador o saldo detectado en un bloque de valor MIFARE.
    // Es informacion interpretada SOLO de lectura; no se escribe nada.
    private sealed class ValorDetectado
    {
        public int Bloque { get; set; }
        public long Valor { get; set; }
        public bool IntegridadValida { get; set; }
    }

    // Construye un texto corto con los contadores/saldos detectados y anade al
    // informe una seccion que verifica la integridad de cada bloque de valor.
    private static string ResumirValores(List<ValorDetectado> valores, StringBuilder texto)
    {
        if (valores.Count == 0)
        {
            return string.Empty;
        }

        texto.AppendLine("=== CONTADORES / SALDO (SOLO LECTURA) ===");
        texto.AppendLine("Bloques con formato de valor MIFARE detectados.");
        texto.AppendLine("La integridad se calcula para VERIFICAR el dato, no para modificarlo.");
        foreach (var v in valores)
        {
            string estado = v.IntegridadValida ? "integridad correcta" : "INTEGRIDAD INVALIDA";
            texto.AppendLine("  Bloque " + v.Bloque + ": valor = " + v.Valor + " (" + estado + ")");
        }
        texto.AppendLine();

        // Para el resumen se muestran los valores cuya integridad es correcta.
        var validos = new List<long>();
        foreach (var v in valores)
        {
            if (v.IntegridadValida)
            {
                validos.Add(v.Valor);
            }
        }

        if (validos.Count == 0)
        {
            return "Valores detectados: ninguno con integridad valida.";
        }

        var sb = new StringBuilder("Contadores detectados: ");
        for (int i = 0; i < validos.Count; i++)
        {
            if (i > 0)
            {
                sb.Append(", ");
            }
            sb.Append(validos[i]);
        }
        return sb.ToString();
    }

    // Interpreta un bloque de 16 bytes como bloque de valor MIFARE estandar y
    // verifica su integridad. Formato: valor (4), valor invertido (4),
    // valor (4), dir, ~dir, dir, ~dir. Devuelve null si no encaja.
    private static ValorDetectado? InterpretarBloqueValor(int numeroBloque, byte[]? datos)
    {
        if (datos == null || datos.Length != 16)
        {
            return null;
        }

        long valor = LeerEntero(datos, 0);
        long valorInvertido = LeerEntero(datos, 4);
        long valorRepetido = LeerEntero(datos, 8);

        // La estructura solo tiene sentido si el valor aparece dos veces y una
        // tercera vez con todos los bits invertidos.
        bool pareceValor = valor == valorRepetido
            && (uint)valor == ~(uint)valorInvertido;
        if (!pareceValor)
        {
            return null;
        }

        // Verificacion de las direcciones: dir, ~dir, dir, ~dir.
        byte dir = datos[12];
        bool direccionesOk = datos[14] == dir
            && datos[13] == (byte)~dir
            && datos[15] == (byte)~dir;

        return new ValorDetectado
        {
            Bloque = numeroBloque,
            Valor = valor,
            IntegridadValida = direccionesOk,
        };
    }

    // Lee un entero de 32 bits en orden little-endian a partir de una posicion.
    private static long LeerEntero(byte[] datos, int inicio)
    {
        return (datos[inicio])
            | ((long)datos[inicio + 1] << 8)
            | ((long)datos[inicio + 2] << 16)
            | ((long)datos[inicio + 3] << 24);
    }

    // Determina un nombre legible del tipo de tarjeta sin conectarse a ella.
    private static string DeterminarTipo(Tag tag)
    {
        var classic = MifareClassic.Get(tag);
        if (classic != null)
        {
            string tamano = classic.Size switch
            {
                320 => "Mini",
                1024 => "1K",
                2048 => "2K",
                4096 => "4K",
                _ => classic.Size + " bytes",
            };
            return "MIFARE Classic " + tamano;
        }

        if (MifareUltralight.Get(tag) != null)
        {
            return "MIFARE Ultralight";
        }
        if (Ndef.Get(tag) != null)
        {
            return "NFC Forum (NDEF)";
        }
        if (NfcA.Get(tag) != null)
        {
            return "NFC-A";
        }

        string[] tecnologias = tag.GetTechList() ?? Array.Empty<string>();
        return tecnologias.Length > 0 ? tecnologias[0] : "Desconocido";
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
    private static void LeerMifareClassic(Tag tag, StringBuilder texto, IReadOnlyList<byte[]> claves, List<ValorDetectado> valores, out int abiertos, out int total)
    {
        abiertos = 0;
        total = 0;

        var mifare = MifareClassic.Get(tag);
        if (mifare == null)
        {
            return;
        }

        texto.AppendLine("=== MIFARE CLASSIC ===");
        try
        {
            mifare.Connect();
            total = mifare.SectorCount;
            texto.AppendLine("Tamano: " + mifare.Size + " bytes");
            texto.AppendLine("Sectores: " + mifare.SectorCount);
            texto.AppendLine("Bloques: " + mifare.BlockCount);
            texto.AppendLine();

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

                abiertos++;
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

                        // Si el bloque tiene formato de valor MIFARE, se interpreta
                        // y se verifica su integridad (solo lectura).
                        var valor = InterpretarBloqueValor(numeroBloque, datos);
                        if (valor != null)
                        {
                            valores.Add(valor);
                        }
                    }
                    catch (Exception)
                    {
                        texto.AppendLine("  Bloque " + numeroBloque + ": no se pudo leer.");
                    }
                }
                texto.AppendLine();
            }

            texto.AppendLine("Sectores abiertos: " + abiertos + " de " + total);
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
