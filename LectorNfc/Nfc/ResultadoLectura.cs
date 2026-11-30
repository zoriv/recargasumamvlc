namespace LectorNfc.Nfc;

// Resultado de leer una tarjeta: un resumen corto para la pantalla principal
// y el informe completo para el visor de volcado.
public class ResultadoLectura
{
    public string Tipo { get; set; } = string.Empty;
    public string Resumen { get; set; } = string.Empty;
    public string Informe { get; set; } = string.Empty;
}
