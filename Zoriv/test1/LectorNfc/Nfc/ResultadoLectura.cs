namespace LectorNfc.Nfc;

// Resultado de leer una tarjeta: un resumen corto para la pantalla principal
// y el informe completo para el visor de volcado.
public class ResultadoLectura
{
    public string Tipo { get; set; } = string.Empty;
    public string Resumen { get; set; } = string.Empty;
    public string Informe { get; set; } = string.Empty;

    // Texto corto para mostrar los contadores o saldos detectados en la tarjeta
    // (viajes, puntos, etc.). Es informacion solo de lectura.
    public string Viajes { get; set; } = string.Empty;
}
