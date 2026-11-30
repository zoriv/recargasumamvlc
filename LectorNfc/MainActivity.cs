using System;
using System.Collections.Generic;
using System.IO;
using Android.App;
using Android.Content;
using Android.Nfc;
using Android.OS;
using Android.Widget;
using LectorNfc.Nfc;

namespace LectorNfc;

// Actividad principal. Solo se encarga de la interfaz y de conectar los botones
// con la logica de lectura y escritura, que vive en el espacio de nombres LectorNfc.Nfc.
[Activity(Label = "@string/app_name", MainLauncher = true)]
public class MainActivity : Activity, NfcAdapter.IReaderCallback
{
    private NfcAdapter? _adaptadorNfc;
    private TextView? _txtEstado;
    private TextView? _txtResultado;
    private EditText? _editDatos;

    // Cuando es verdadero, la proxima tarjeta detectada se intentara escribir.
    private bool _modoEscritura;

    // Guarda el ultimo informe para copiar, compartir o guardar.
    private string _ultimoInforme = string.Empty;

    // Lista de claves combinada (por defecto + las del usuario).
    private IReadOnlyList<byte[]> _claves = Array.Empty<byte[]>();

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

        CargarClaves();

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

    // Combina las claves por defecto con las que el usuario haya puesto en claves.txt.
    private void CargarClaves()
    {
        var adicionales = new List<byte[]>();
        try
        {
            var carpeta = GetExternalFilesDir(null)?.AbsolutePath;
            if (!string.IsNullOrEmpty(carpeta))
            {
                string ruta = Path.Combine(carpeta, ClavesMifare.NombreArchivoClaves);
                adicionales = ClavesMifare.CargarDesdeArchivo(ruta);
            }
        }
        catch (Exception)
        {
            // Si falla la lectura del archivo, se usan solo las claves por defecto.
        }

        _claves = ClavesMifare.Combinar(adicionales);
    }

    protected override void OnResume()
    {
        base.OnResume();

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
            string texto = string.Empty;
            RunOnUiThread(() => { texto = _editDatos?.Text ?? string.Empty; });
            System.Threading.Thread.Sleep(50);

            string resultado = EscritorMifare.Escribir(tag, texto);
            MostrarResultado(resultado);
        }
        else
        {
            string informe = LectorMifare.LeerTarjeta(tag, _claves);
            MostrarResultado(informe);
        }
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
