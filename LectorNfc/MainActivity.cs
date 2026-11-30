using System;
using System.IO;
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

    // Guarda el ultimo informe para copiar, compartir o guardar.
    private string _ultimoInforme = string.Empty;

    protected override void OnCreate(Bundle? savedInstanceState)
    {
        base.OnCreate(savedInstanceState);
        SetContentView(Resource.Layout.activity_main);

        _txtEstado = FindViewById<TextView>(Resource.Id.txtEstado);
        _txtResultado = FindViewById<TextView>(Resource.Id.txtResultado);
        _editDatos = FindViewById<EditText>(Resource.Id.editDatos);

        var btnLectura = FindViewById<Button>(Resource.Id.btnModoLectura);
        var btnEscritura = FindViewById<Button>(Resource.Id.btnModoEscritura);
        var btnCopiar = FindViewById<Button>(Resource.Id.btnCopiar);
        var btnCompartir = FindViewById<Button>(Resource.Id.btnCompartir);
        var btnGuardar = FindViewById<Button>(Resource.Id.btnGuardar);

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

        if (btnCopiar != null)
        {
            btnCopiar.Click += (s, e) => CopiarAlPortapapeles();
        }

        if (btnCompartir != null)
        {
            btnCompartir.Click += (s, e) => CompartirInforme();
        }

        if (btnGuardar != null)
        {
            btnGuardar.Click += (s, e) => GuardarInforme();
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

    // Lee toda la informacion disponible de la tarjeta: identificador, tecnologias,
    // datos NFC-A, contenido MIFARE Classic, MIFARE Ultralight y mensajes NDEF.
    private void LeerTarjeta(Tag tag)
    {
        var texto = new StringBuilder();

        byte[] identificador = tag.GetId() ?? Array.Empty<byte>();
        texto.AppendLine("=== INFORMACION GENERAL ===");
        texto.AppendLine("UID: " + BytesAHex(identificador));
        texto.AppendLine("Longitud UID: " + identificador.Length + " bytes");

        string[] tecnologias = tag.GetTechList() ?? Array.Empty<string>();
        texto.AppendLine("Tecnologias:");
        foreach (var tecnologia in tecnologias)
        {
            texto.AppendLine("  - " + tecnologia);
        }
        texto.AppendLine();

        LeerDatosNfcA(tag, texto);
        LeerMifareClassic(tag, texto);
        LeerMifareUltralight(tag, texto);
        LeerNdef(tag, texto);

        MostrarResultado(texto.ToString());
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
        texto.AppendLine("ATQA: " + BytesAHex(nfca.GetAtqa()));
        texto.AppendLine("SAK: 0x" + nfca.Sak.ToString("X2"));
        texto.AppendLine();
    }

    // Lee el contenido de una tarjeta MIFARE Classic probando claves por defecto
    // tanto con la clave A como con la clave B.
    private static void LeerMifareClassic(Tag tag, StringBuilder texto)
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

            for (int sector = 0; sector < mifare.SectorCount; sector++)
            {
                byte[]? claveA = BuscarClave(mifare, sector, usarClaveA: true);
                byte[]? claveB = claveA == null ? BuscarClave(mifare, sector, usarClaveA: false) : null;

                byte[]? claveValida = claveA ?? claveB;
                string tipoClave = claveA != null ? "A" : "B";

                if (claveValida == null)
                {
                    texto.AppendLine("Sector " + sector + ": no se pudo autenticar con claves por defecto.");
                    continue;
                }

                texto.AppendLine("Sector " + sector + " (clave " + tipoClave + " " + BytesAHex(claveValida) + "):");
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

            // Se leen las paginas en bloques de 4 (cada lectura devuelve 16 bytes).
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
                            texto.AppendLine("  Pagina " + (pagina + i) + ": " + BytesAHex(pag));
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

        // Registro de texto: el primer byte indica la longitud del codigo de idioma.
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
            // Si falla, se muestra en hexadecimal mas abajo.
        }

        return BytesAHex(carga);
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

    // Escribe el texto introducido en un bloque de datos de una tarjeta en blanco.
    // Solo autentica con la clave por defecto de fabrica y nunca toca el bloque 0
    // ni los bloques de claves (traileres de sector).
    private void EscribirEnTarjeta(Tag tag)
    {
        string textoUsuario = string.Empty;
        RunOnUiThread(() => { textoUsuario = _editDatos?.Text ?? string.Empty; });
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
    private static byte[]? BuscarClave(MifareClassic mifare, int sector, bool usarClaveA)
    {
        foreach (var clave in ClavesPorDefecto)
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

    // Copia el ultimo informe al portapapeles del telefono.
    private void CopiarAlPortapapeles()
    {
        if (string.IsNullOrEmpty(_ultimoInforme))
        {
            MostrarAviso("No hay nada que copiar todavia.");
            return;
        }

        var portapapeles = (ClipboardManager?)GetSystemService(ClipboardService);
        if (portapapeles != null)
        {
            var datos = ClipData.NewPlainText("Lectura NFC", _ultimoInforme);
            portapapeles.PrimaryClip = datos;
            MostrarAviso("Informe copiado al portapapeles.");
        }
    }

    // Comparte el ultimo informe con otras aplicaciones.
    private void CompartirInforme()
    {
        if (string.IsNullOrEmpty(_ultimoInforme))
        {
            MostrarAviso("No hay nada que compartir todavia.");
            return;
        }

        var intencion = new Intent(Intent.ActionSend);
        intencion.SetType("text/plain");
        intencion.PutExtra(Intent.ExtraText, _ultimoInforme);
        StartActivity(Intent.CreateChooser(intencion, "Compartir lectura NFC"));
    }

    // Guarda el ultimo informe en un archivo de texto dentro de la carpeta de la app.
    private void GuardarInforme()
    {
        if (string.IsNullOrEmpty(_ultimoInforme))
        {
            MostrarAviso("No hay nada que guardar todavia.");
            return;
        }

        try
        {
            var carpeta = GetExternalFilesDir(null)?.AbsolutePath ?? FilesDir!.AbsolutePath;
            string nombre = "lectura_" + DateTime.Now.ToString("yyyyMMdd_HHmmss") + ".txt";
            string ruta = Path.Combine(carpeta, nombre);
            File.WriteAllText(ruta, _ultimoInforme);
            MostrarAviso("Guardado en: " + ruta);
        }
        catch (Exception ex)
        {
            MostrarAviso("No se pudo guardar: " + ex.Message);
        }
    }

    private void MostrarAviso(string mensaje)
    {
        RunOnUiThread(() => Toast.MakeText(this, mensaje, ToastLength.Long)?.Show());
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
        _ultimoInforme = mensaje;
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
