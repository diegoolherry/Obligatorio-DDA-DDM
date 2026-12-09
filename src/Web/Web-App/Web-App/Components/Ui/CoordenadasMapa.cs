namespace Web_App.Components.Ui;

// Cálculos del mapa que no dependen de Leaflet, separados para poder probarlos sin navegador (tests/WebMap).
public static class CoordenadasMapa
{
    // Latitud entre -90 y 90 y longitud entre -180 y 180, bordes incluidos: el mismo rango que valida la API.
    public static bool EnRango(decimal latitud, decimal longitud) =>
        latitud is >= -90 and <= 90 && longitud is >= -180 and <= 180;

    // Leaflet repite el mundo hacia los costados; un clic en otra copia da, por ejemplo, 190 en vez de -170.
    // Se suma 180, se toma el resto de dividir por 360 (siempre positivo) y se resta 180: queda en [-180, 180).
    public static double NormalizarLongitud(double longitud) => ((longitud + 180) % 360 + 360) % 360 - 180;

    // Coordenada de un clic: longitud normalizada y ambas con 6 decimales, lo máximo que acepta la API.
    public static (decimal Latitud, decimal Longitud) DesdeClic(double latitud, double longitud) =>
        (Math.Round((decimal)latitud, 6), Math.Round((decimal)NormalizarLongitud(longitud), 6));
}
