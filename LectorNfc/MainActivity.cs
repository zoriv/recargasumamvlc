using System;
using System.Text;
using Android.App;
using Android.Content;
using Android.Nfc;
using Android.Nfc.Tech;
using Android.OS;
using Android.Widget;

namespace LectorNfc;

// Actividad principal. Gestiona el lector NFC y muestra el contenido de la tarjeta.
// La escritura solo se permite sobre tarjetas en blanco con las claves por defecto.
[Activity(Label = "@string/app_name", MainLauncher = true)]
public class MainActivity : Activity, NfcAdapter.IReaderCallback
{
    // Claves por defecto, publicas y bien conocidas, usadas para intentar leer
    // los sectores de una tarjeta MIFARE Classic. No incluye claves de ninguna
    // tarjeta concreta de transporte.
    private static readonly byte[][] ClavesPorDefecto =
    {
        new byte[] { 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF },
        new byte[] { 0x00, 0x00, 0x00, 0x00, 0x00, 0x00 },
        new byte[] { 0xA0, 0xA1, 0xA2, 0xA3, 0xA4, 0xA5 },
        new byte[] { 0xD3, 0xF7, 0xD3, 0xF7, 0xD3, 0xF7 },
        new byte[] { 0xA0, 0xB0, 0xC0, 0xD0, 0xE0, 0xF0 },
        new byte[] { 0xB0, 0xB1, 0xB2, 0xB3, 0xB4, 0xB5 },
    };

    private NfcAdapter? _adaptadorNfc;
    private TextView? _txtEstado;
    private TextView? _txtResultado;
    private EditText? _editDatos;

    // Cuando es verdadero, la proxima tarjeta detectada se intentara escribir
    // en lugar de leer.
    private bool _modoEscritura;

    protected override void OnCreate(Bundle? savedInstanceState)
    {
        base.OnCreate(savedInstanceState);
        SetContentView(Resource.Layout.activity_main);

        _txtEstado = FindViewById<TextView>(Resource.Id.txtEstado);
        _txtResultado = FindViewById<TextView>(Resource.Id.txtResultado);
        _editDatos = FindViewById<EditText>(Resource.Id.editDatos);

        var btnLectura = FindViewById<Button>(Resource.Id.btnModoLectura);
        var btnEscritura = FindViewById<Button>(Resource.Id.btnModoEscritura);

        if (btnLectura != null)
        {
            btnLectura.Click += (s, e) =>
            {
                _modoEscritura = false;
                MostrarEstado("Modo lectura activado. Acerca una tarjeta.");
            };
        }

        if (btnEscritura != null)
        {
            btnEscritura.Click += (s, e) =>
            {
                _modoEscritura = true;
                MostrarEstado("Modo escritura activado. Acerca una tarjeta en blanco.");
            };
        }

        _adaptadorNfc = NfcAdapter.GetDefaultAdapter(this);
        if (_adaptadorNfc == null)
        {
            MostrarEstado("Este dispositivo no tiene NFC.");
        }
        else if (!_adaptadorNfc.IsEnabled)
        {
            MostrarEstado("El NFC esta desactivado. Activalo en los ajustes del telefono.");
        }
    }

    protected override void OnResume()
    {
        base.OnResume();

        // Activa el modo lector en primer plano mientras la pantalla esta visible.
        if (_adaptadorNfc != null && _adaptadorNfc.IsEnabled)
        {
            var banderas = NfcReaderFlags.NfcA
                         | NfcReaderFlags.NfcB
                         | NfcReaderFlags.NfcF
                         | NfcReaderFlags.NfcV
                         | NfcReaderFlags.SkipNdefCheck;

            _adaptadorNfc.EnableReaderMode(this, this, banderas, null);
        }
    }

    protected override void OnPause()
    {
        base.OnPause();
        _adaptadorNfc?.DisableReaderMode(this);
    }

    // Se ejecuta en un hilo secundario cada vez que se detecta una tarjeta.
    public void OnTagDiscovered(Tag? tag)
    {
        if (tag == null)
        {
            return;
        }

        if (_modoEscritura)
        {
            EscribirEnTarjeta(tag);
        }
        else
        {
            LeerTarjeta(tag);
        }
    }

    // Lee el identificador, las tecnologias y, si es MIFARE Classic, el contenido
    // de los sectores accesibles con las claves por defecto.
    private void LeerTarjeta(Tag tag)
    {
        var texto = new StringBuilder();

        byte[] identificador = tag.GetId() ?? Array.Empty<byte>();
        texto.AppendLine("UID: " + BytesAHex(identificador));

        string[] tecnologias = tag.GetTechList() ?? Array.Empty<string>();
        texto.AppendLine("Tecnologias:");
        foreach (var tecnologia in tecnologias)
        {
            texto.AppendLine("  - " + tecnologia);
        }
        texto.AppendLine();

        var mifare = MifareClassic.Get(tag);
        if (mifare == null)
        {
            texto.AppendLine("La tarjeta no es MIFARE Classic. Solo se muestra el UID y las tecnologias.");
            MostrarResultado(texto.ToString());
            return;
        }

        try
        {
            mifare.Connect();
            texto.AppendLine("Tipo MIFARE Classic detectado.");
            texto.AppendLine("Tamano: " + mifare.Size + " bytes");
            texto.AppendLine("Sectores: " + mifare.SectorCount);
            texto.AppendLine("Bloques: " + mifare.BlockCount);
            texto.AppendLine();

            for (int sector = 0; sector < mifare.SectorCount; sector++)
            {
                byte[]? claveValida = BuscarClave(mifare, sector);
                if (claveValida == null)
                {
                    texto.AppendLine("Sector " + sector + ": no se pudo autenticar con claves por defecto.");
                    continue;
                }

                texto.AppendLine("Sector " + sector + " (clave " + BytesAHex(claveValida) + "):");
                int primerBloque = mifare.SectorToBlock(sector);
                int bloquesEnSector = mifare.GetBlockCountInSector(sector);

                for (int i = 0; i < bloquesEnSector; i++)
                {
                    int numeroBloque = primerBloque + i;
                    try
                    {
                        byte[]? datos = mifare.ReadBlock(numeroBloque);
                        texto.AppendLine("  Bloque " + numeroBloque + ": " + BytesAHex(datos));
                    }
                    catch (Exception)
                    {
                        texto.AppendLine("  Bloque " + numeroBloque + ": no se pudo leer.");
                    }
                }
                texto.AppendLine();
            }
        }
        catch (Exception ex)
        {
            texto.AppendLine("Error al leer la tarjeta: " + ex.Message);
        }
        finally
        {
            try { mifare.Close(); } catch (Exception) { }
        }

        MostrarResultado(texto.ToString());
    }

    // Escribe el texto introducido en un bloque de datos de una tarjeta en blanco.
    // Solo autentica con la clave por defecto de fabrica y nunca toca el bloque 0
    // ni los bloques de claves (traileres de sector).
    private void EscribirEnTarjeta(Tag tag)
    {
        string textoUsuario = string.Empty;
        RunOnUiThread(() => { textoUsuario = _editDatos?.Text ?? string.Empty; });

        // Pequena espera para que el hilo de interfaz asigne el texto.
        System.Threading.Thread.Sleep(50);

        var mifare = MifareClassic.Get(tag);
        if (mifare == null)
        {
            MostrarResultado("La tarjeta no es MIFARE Classic. No se puede escribir.");
            return;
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
                MostrarResultado("No se pudo autenticar con la clave por defecto. "
                    + "Esto indica que la tarjeta no esta en blanco; no se escribe nada.");
                return;
            }

            int primerBloque = mifare.SectorToBlock(sector);

            // Proteccion: nunca escribir en el bloque 0 ni en el bloque de claves.
            if (primerBloque == 0 || EsBloqueDeClaves(primerBloque))
            {
                MostrarResultado("Bloque no permitido para escritura. Operacion cancelada.");
                return;
            }

            byte[] datos = TextoABloque(textoUsuario);
            mifare.WriteBlock(primerBloque, datos);

            MostrarResultado("Escritura correcta en el bloque " + primerBloque + "." + "\n"
                + "Contenido: " + BytesAHex(datos) + "\n"
                + "Texto: " + textoUsuario);
        }
        catch (Exception ex)
        {
            MostrarResultado("Error al escribir: " + ex.Message);
        }
        finally
        {
            try { mifare.Close(); } catch (Exception) { }
        }
    }

    // Intenta autenticar un sector con cada clave por defecto y devuelve la que funcione.
    private static byte[]? BuscarClave(MifareClassic mifare, int sector)
    {
        foreach (var clave in ClavesPorDefecto)
        {
            try
            {
                if (mifare.AuthenticateSectorWithKeyA(sector, clave))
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

    private static string BytesAHex(byte[]? datos)
    {
        if (datos == null || datos.Length == 0)
        {
            return "(vacio)";
        }
        return BitConverter.ToString(datos).Replace("-", " ");
    }

    private void MostrarEstado(string mensaje)
    {
        RunOnUiThread(() =>
        {
            if (_txtEstado != null)
            {
                _txtEstado.Text = mensaje;
            }
        });
    }

    private void MostrarResultado(string mensaje)
    {
        RunOnUiThread(() =>
        {
            if (_txtResultado != null)
            {
                _txtResultado.Text = mensaje;
            }
            if (_txtEstado != null)
            {
                _txtEstado.Text = "Tarjeta procesada. Acerca otra cuando quieras.";
            }
        });
    }
}
