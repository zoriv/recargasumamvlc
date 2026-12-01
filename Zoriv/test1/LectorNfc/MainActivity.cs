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

// Actividad principal. Gestiona la interfaz (inicio, volcado y claves) con una
// barra de navegacion inferior, y conecta los botones con la logica de
// lectura, escritura y gestion de claves.
[Activity(Label = "@string/app_name", MainLauncher = true, Theme = "@style/AppTheme")]
public class MainActivity : Activity, NfcAdapter.IReaderCallback
{
    private static readonly Color ColorActivo = Color.ParseColor("#2CD9A5");
    private static readonly Color ColorInactivo = Color.ParseColor("#7E8B99");

    private NfcAdapter? _adaptadorNfc;

    private TextView? _txtTitulo;
    private ImageView? _btnAtras;
    private ImageView? _btnAjustes;
    private TextView? _txtEstado;
    private TextView? _txtResumen;
    private TextView? _txtResultado;
    private TextView? _txtStatTipo;
    private TextView? _txtStatClaves;
    private TextView? _txtClavesInfo;
    private TextView? _txtListaClaves;
    private EditText? _editDatos;
    private EditText? _editClave;

    private Android.Views.View? _panelInicio;
    private Android.Views.View? _panelVolcado;
    private Android.Views.View? _panelClaves;

    private ImageView? _iconInicio;
    private ImageView? _iconVolcado;
    private ImageView? _iconClaves;
    private TextView? _labelInicio;
    private TextView? _labelVolcado;
    private TextView? _labelClaves;

    private bool _modoEscritura;
    private string _ultimoInforme = string.Empty;
    private IReadOnlyList<byte[]> _claves = Array.Empty<byte[]>();

    protected override void OnCreate(Bundle? savedInstanceState)
    {
        base.OnCreate(savedInstanceState);
        SetContentView(Resource.Layout.activity_main);

        _txtTitulo = FindViewById<TextView>(Resource.Id.txtTitulo);
        _btnAtras = FindViewById<ImageView>(Resource.Id.btnAtras);
        _btnAjustes = FindViewById<ImageView>(Resource.Id.btnAjustes);
        if (_btnAtras != null) _btnAtras.Click += (s, e) => SeleccionarSeccion(0);
        if (_btnAjustes != null) _btnAjustes.Click += (s, e) => SeleccionarSeccion(2);

        _txtEstado = FindViewById<TextView>(Resource.Id.txtEstado);
        _txtResumen = FindViewById<TextView>(Resource.Id.txtResumen);
        _txtResultado = FindViewById<TextView>(Resource.Id.txtResultado);
        _txtStatTipo = FindViewById<TextView>(Resource.Id.txtStatTipo);
        _txtStatClaves = FindViewById<TextView>(Resource.Id.txtStatClaves);
        _txtClavesInfo = FindViewById<TextView>(Resource.Id.txtClavesInfo);
        _txtListaClaves = FindViewById<TextView>(Resource.Id.txtListaClaves);
        _editDatos = FindViewById<EditText>(Resource.Id.editDatos);
        _editClave = FindViewById<EditText>(Resource.Id.editClave);

        _panelInicio = FindViewById<Android.Views.View>(Resource.Id.panelInicio);
        _panelVolcado = FindViewById<Android.Views.View>(Resource.Id.panelVolcado);
        _panelClaves = FindViewById<Android.Views.View>(Resource.Id.panelClaves);

        _iconInicio = FindViewById<ImageView>(Resource.Id.iconInicio);
        _iconVolcado = FindViewById<ImageView>(Resource.Id.iconVolcado);
        _iconClaves = FindViewById<ImageView>(Resource.Id.iconClaves);
        _labelInicio = FindViewById<TextView>(Resource.Id.labelInicio);
        _labelVolcado = FindViewById<TextView>(Resource.Id.labelVolcado);
        _labelClaves = FindViewById<TextView>(Resource.Id.labelClaves);

        var navInicio = FindViewById<Android.Views.View>(Resource.Id.navInicio);
        var navVolcado = FindViewById<Android.Views.View>(Resource.Id.navVolcado);
        var navClaves = FindViewById<Android.Views.View>(Resource.Id.navClaves);
        if (navInicio != null) navInicio.Click += (s, e) => SeleccionarSeccion(0);
        if (navVolcado != null) navVolcado.Click += (s, e) => SeleccionarSeccion(1);
        if (navClaves != null) navClaves.Click += (s, e) => SeleccionarSeccion(2);

        var btnCopiar = FindViewById<Button>(Resource.Id.btnCopiar);
        var btnCompartir = FindViewById<Button>(Resource.Id.btnCompartir);
        var btnGuardar = FindViewById<Button>(Resource.Id.btnGuardar);
        var btnVerVolcado = FindViewById<Button>(Resource.Id.btnVerVolcado);
        var btnAnadirClave = FindViewById<Button>(Resource.Id.btnAnadirClave);
        var btnBorrarClaves = FindViewById<Button>(Resource.Id.btnBorrarClaves);
        var switchEscritura = FindViewById<Switch>(Resource.Id.switchEscritura);

        if (btnCopiar != null) btnCopiar.Click += (s, e) => CopiarAlPortapapeles();
        if (btnCompartir != null) btnCompartir.Click += (s, e) => CompartirInforme();
        if (btnGuardar != null) btnGuardar.Click += (s, e) => GuardarInforme();
        if (btnVerVolcado != null) btnVerVolcado.Click += (s, e) => SeleccionarSeccion(1);
        if (btnAnadirClave != null) btnAnadirClave.Click += (s, e) => AnadirClave();
        if (btnBorrarClaves != null) btnBorrarClaves.Click += (s, e) => BorrarClaves();
        if (switchEscritura != null) switchEscritura.CheckedChange += (s, e) =>
        {
            _modoEscritura = e.IsChecked;
            MostrarEstado(_modoEscritura
                ? "Modo escritura activado. Acerca una tarjeta en blanco."
                : "Modo lectura activado. Acerca una tarjeta.");
        };

        SeleccionarSeccion(0);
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

    // Cambia la seccion visible y resalta el icono correspondiente.
    private void SeleccionarSeccion(int indice)
    {
        if (_panelInicio != null) _panelInicio.Visibility = indice == 0 ? Android.Views.ViewStates.Visible : Android.Views.ViewStates.Gone;
        if (_panelVolcado != null) _panelVolcado.Visibility = indice == 1 ? Android.Views.ViewStates.Visible : Android.Views.ViewStates.Gone;
        if (_panelClaves != null) _panelClaves.Visibility = indice == 2 ? Android.Views.ViewStates.Visible : Android.Views.ViewStates.Gone;

        // Cabecera: titulo segun la seccion, flecha atras fuera del inicio y
        // engranaje solo en el inicio.
        if (_txtTitulo != null)
        {
            _txtTitulo.Text = indice switch
            {
                1 => GetString(Resource.String.nav_volcado),
                2 => GetString(Resource.String.nav_claves),
                _ => GetString(Resource.String.titulo),
            };
        }
        if (_btnAtras != null)
        {
            _btnAtras.Visibility = indice == 0 ? Android.Views.ViewStates.Gone : Android.Views.ViewStates.Visible;
        }
        if (_btnAjustes != null)
        {
            _btnAjustes.Visibility = indice == 0 ? Android.Views.ViewStates.Visible : Android.Views.ViewStates.Gone;
        }

        EstiloNav(_iconInicio, _labelInicio, indice == 0);
        EstiloNav(_iconVolcado, _labelVolcado, indice == 1);
        EstiloNav(_iconClaves, _labelClaves, indice == 2);
    }

    private static void EstiloNav(ImageView? icono, TextView? etiqueta, bool activo)
    {
        Color color = activo ? ColorActivo : ColorInactivo;
        icono?.SetColorFilter(color);
        etiqueta?.SetTextColor(color);
    }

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

        if (_txtStatClaves != null)
        {
            _txtStatClaves.Text = _claves.Count.ToString();
        }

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

    // Muestra el resultado de una lectura: resumen e indicadores en el inicio y
    // el volcado completo, cambiando a la seccion de volcado automaticamente.
    private void MostrarLectura(ResultadoLectura lectura)
    {
        _ultimoInforme = lectura.Informe;
        RunOnUiThread(() =>
        {
            if (_txtResumen != null) _txtResumen.Text = lectura.Resumen;
            if (_txtResultado != null) _txtResultado.Text = lectura.Informe;
            if (_txtStatTipo != null) _txtStatTipo.Text = lectura.Tipo;
            if (_txtEstado != null)
            {
                _txtEstado.Text = string.IsNullOrEmpty(lectura.Viajes)
                    ? "Tarjeta leida. Acerca otra cuando quieras."
                    : "Tarjeta leida. " + lectura.Viajes;
            }
            SeleccionarSeccion(1);
        });
    }

    private void MostrarResultado(string titulo, string mensaje)
    {
        _ultimoInforme = titulo + "\n" + mensaje;
        RunOnUiThread(() =>
        {
            if (_txtResultado != null) _txtResultado.Text = _ultimoInforme;
            if (_txtEstado != null) _txtEstado.Text = "Operacion completada.";
            SeleccionarSeccion(1);
        });
    }
}
