using System;
using System.Collections.Generic;
using System.IO;
using Android.App;
using Android.Content;
using Android.Graphics;
using Android.Nfc;
using Android.OS;
using Android.Widget;
using LectorNfc.Nfc;

namespace LectorNfc;

// Actividad principal. Gestiona la interfaz con pestanas y conecta los botones
// con la logica de lectura, escritura y gestion de claves.
[Activity(Label = "@string/app_name", MainLauncher = true, Theme = "@style/AppTheme")]
public class MainActivity : Activity, NfcAdapter.IReaderCallback
{
    private NfcAdapter? _adaptadorNfc;

    private TextView? _txtEstado;
    private TextView? _txtResumen;
    private TextView? _txtResultado;
    private TextView? _txtClavesInfo;
    private TextView? _txtListaClaves;
    private EditText? _editDatos;
    private EditText? _editClave;

    private TextView? _tabLeer;
    private TextView? _tabVolcado;
    private TextView? _tabClaves;
    private Android.Views.View? _panelLeer;
    private Android.Views.View? _panelVolcado;
    private Android.Views.View? _panelClaves;

    private bool _modoEscritura;
    private string _ultimoInforme = string.Empty;
    private IReadOnlyList<byte[]> _claves = Array.Empty<byte[]>();

    protected override void OnCreate(Bundle? savedInstanceState)
    {
        base.OnCreate(savedInstanceState);
        SetContentView(Resource.Layout.activity_main);

        _txtEstado = FindViewById<TextView>(Resource.Id.txtEstado);
        _txtResumen = FindViewById<TextView>(Resource.Id.txtResumen);
        _txtResultado = FindViewById<TextView>(Resource.Id.txtResultado);
        _txtClavesInfo = FindViewById<TextView>(Resource.Id.txtClavesInfo);
        _txtListaClaves = FindViewById<TextView>(Resource.Id.txtListaClaves);
        _editDatos = FindViewById<EditText>(Resource.Id.editDatos);
        _editClave = FindViewById<EditText>(Resource.Id.editClave);

        _tabLeer = FindViewById<TextView>(Resource.Id.tabLeer);
        _tabVolcado = FindViewById<TextView>(Resource.Id.tabVolcado);
        _tabClaves = FindViewById<TextView>(Resource.Id.tabClaves);
        _panelLeer = FindViewById<Android.Views.View>(Resource.Id.panelLeer);
        _panelVolcado = FindViewById<Android.Views.View>(Resource.Id.panelVolcado);
        _panelClaves = FindViewById<Android.Views.View>(Resource.Id.panelClaves);

        if (_tabLeer != null) _tabLeer.Click += (s, e) => SeleccionarPestana(0);
        if (_tabVolcado != null) _tabVolcado.Click += (s, e) => SeleccionarPestana(1);
        if (_tabClaves != null) _tabClaves.Click += (s, e) => SeleccionarPestana(2);

        var btnCopiar = FindViewById<Button>(Resource.Id.btnCopiar);
        var btnCompartir = FindViewById<Button>(Resource.Id.btnCompartir);
        var btnGuardar = FindViewById<Button>(Resource.Id.btnGuardar);
        var btnAnadirClave = FindViewById<Button>(Resource.Id.btnAnadirClave);
        var btnBorrarClaves = FindViewById<Button>(Resource.Id.btnBorrarClaves);
        var switchEscritura = FindViewById<Switch>(Resource.Id.switchEscritura);

        if (btnCopiar != null) btnCopiar.Click += (s, e) => CopiarAlPortapapeles();
        if (btnCompartir != null) btnCompartir.Click += (s, e) => CompartirInforme();
        if (btnGuardar != null) btnGuardar.Click += (s, e) => GuardarInforme();
        if (btnAnadirClave != null) btnAnadirClave.Click += (s, e) => AnadirClave();
        if (btnBorrarClaves != null) btnBorrarClaves.Click += (s, e) => BorrarClaves();
        if (switchEscritura != null) switchEscritura.CheckedChange += (s, e) =>
        {
            _modoEscritura = e.IsChecked;
            MostrarEstado(_modoEscritura
                ? "Modo escritura activado. Acerca una tarjeta en blanco."
                : "Modo lectura activado. Acerca una tarjeta.");
        };

        SeleccionarPestana(0);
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

    // Cambia la pestana visible y resalta la seleccionada.
    private void SeleccionarPestana(int indice)
    {
        if (_panelLeer != null) _panelLeer.Visibility = indice == 0 ? Android.Views.ViewStates.Visible : Android.Views.ViewStates.Gone;
        if (_panelVolcado != null) _panelVolcado.Visibility = indice == 1 ? Android.Views.ViewStates.Visible : Android.Views.ViewStates.Gone;
        if (_panelClaves != null) _panelClaves.Visibility = indice == 2 ? Android.Views.ViewStates.Visible : Android.Views.ViewStates.Gone;

        EstiloPestana(_tabLeer, indice == 0);
        EstiloPestana(_tabVolcado, indice == 1);
        EstiloPestana(_tabClaves, indice == 2);
    }

    private static void EstiloPestana(TextView? pestana, bool seleccionada)
    {
        if (pestana == null)
        {
            return;
        }

        if (seleccionada)
        {
            pestana.SetBackgroundResource(Resource.Drawable.tab_seleccionado);
            pestana.SetTextColor(Color.White);
        }
        else
        {
            pestana.Background = null;
            pestana.SetTextColor(Color.ParseColor("#607D8B"));
        }
    }

    // Ruta del archivo de claves del usuario, dentro de la carpeta privada de la app.
    private string RutaClaves()
    {
        var carpeta = GetExternalFilesDir(null)?.AbsolutePath ?? FilesDir!.AbsolutePath;
        return System.IO.Path.Combine(carpeta, ClavesMifare.NombreArchivoClaves);
    }

    // Combina las claves por defecto con las del usuario y actualiza la pantalla.
    private void CargarClaves()
    {
        var adicionales = new List<byte[]>();
        try
        {
            adicionales = ClavesMifare.CargarDesdeArchivo(RutaClaves());
        }
        catch (Exception)
        {
            // Si falla, se usan solo las claves por defecto.
        }

        _claves = ClavesMifare.Combinar(adicionales);

        if (_txtClavesInfo != null)
        {
            _txtClavesInfo.Text = "Claves totales: " + _claves.Count
                + " (" + ClavesMifare.Predeterminadas.Length + " por defecto + " + adicionales.Count + " tuyas)";
        }

        if (_txtListaClaves != null)
        {
            if (adicionales.Count == 0)
            {
                _txtListaClaves.Text = "No has anadido claves propias todavia.";
            }
            else
            {
                var lista = new System.Text.StringBuilder("Tus claves:\n");
                foreach (var clave in adicionales)
                {
                    lista.AppendLine("  " + Utilidades.BytesAHex(clave));
                }
                _txtListaClaves.Text = lista.ToString();
            }
        }
    }

    // Anade una clave escrita por el usuario al archivo claves.txt.
    private void AnadirClave()
    {
        string entrada = (_editClave?.Text ?? string.Empty).Trim().Replace(" ", "").Replace(":", "");
        if (entrada.Length != 12 || !EsHexadecimal(entrada))
        {
            MostrarAviso("La clave debe tener 12 digitos hexadecimales.");
            return;
        }

        try
        {
            File.AppendAllText(RutaClaves(), entrada.ToUpperInvariant() + System.Environment.NewLine);
            if (_editClave != null)
            {
                _editClave.Text = string.Empty;
            }
            CargarClaves();
            MostrarAviso("Clave anadida.");
        }
        catch (Exception ex)
        {
            MostrarAviso("No se pudo guardar la clave: " + ex.Message);
        }
    }

    // Borra todas las claves propias del usuario (no afecta a las por defecto).
    private void BorrarClaves()
    {
        try
        {
            string ruta = RutaClaves();
            if (File.Exists(ruta))
            {
                File.Delete(ruta);
            }
            CargarClaves();
            MostrarAviso("Se han borrado tus claves.");
        }
        catch (Exception ex)
        {
            MostrarAviso("No se pudieron borrar: " + ex.Message);
        }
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
            MostrarResultado("ESCRITURA", resultado);
        }
        else
        {
            ResultadoLectura lectura = LectorMifare.LeerTarjeta(tag, _claves);
            MostrarLectura(lectura);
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
            string ruta = System.IO.Path.Combine(carpeta, nombre);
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

    // Muestra el resultado de una lectura: resumen en la pestana Leer y el
    // volcado completo en la pestana Volcado, a la que se cambia automaticamente.
    private void MostrarLectura(ResultadoLectura lectura)
    {
        _ultimoInforme = lectura.Informe;
        RunOnUiThread(() =>
        {
            if (_txtResumen != null) _txtResumen.Text = lectura.Resumen;
            if (_txtResultado != null) _txtResultado.Text = lectura.Informe;
            if (_txtEstado != null) _txtEstado.Text = "Tarjeta leida. Acerca otra cuando quieras.";
            SeleccionarPestana(1);
        });
    }

    // Muestra un mensaje generico (por ejemplo, el resultado de una escritura).
    private void MostrarResultado(string titulo, string mensaje)
    {
        _ultimoInforme = titulo + "\n" + mensaje;
        RunOnUiThread(() =>
        {
            if (_txtResultado != null) _txtResultado.Text = _ultimoInforme;
            if (_txtEstado != null) _txtEstado.Text = "Operacion completada.";
            SeleccionarPestana(1);
        });
    }
}
