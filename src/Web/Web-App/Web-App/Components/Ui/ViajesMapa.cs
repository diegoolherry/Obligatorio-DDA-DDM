using System.Net;
using System.Globalization;
using Web_App.Models.Location;

namespace Web_App.Components.Ui;

// Lógica del mapa de viajes en curso que no depende de Leaflet, separada para probarla sin navegador (tests/WebMap).
public static class ViajesMapa
{
    /// <summary>Un marcador: servicio, posición y etiqueta ya codificada en HTML (Leaflet la inserta como HTML crudo).</summary>
    public sealed record Marcador(string ServicioId, double Latitud, double Longitud, string Etiqueta);

    // «Ruta · servicio S-1 · salida 08:30». Se codifica porque la ruta viene de datos y Leaflet no escapa el texto.
    public static string Etiqueta(ViajeEnCursoDto viaje) => WebUtility.HtmlEncode(
        $"{viaje.Ruta} · servicio {viaje.ServicioId} · salida {viaje.Salida.ToString("HH:mm", CultureInfo.InvariantCulture)}");

    // Un marcador por viaje con coordenada válida; los de fuera de rango se omiten.
    public static List<Marcador> Marcadores(IEnumerable<ViajeEnCursoDto> viajes) =>
        viajes.Where(v => CoordenadasMapa.EnRango(v.Latitud, v.Longitud))
            .Select(v => new Marcador(v.ServicioId, (double)v.Latitud, (double)v.Longitud, Etiqueta(v)))
            .ToList();

    // Se redibuja solo si cambió algún servicio, posición o etiqueta; un refresco igual no parpadea.
    public static bool Cambio(IReadOnlyList<Marcador> anteriores, IReadOnlyList<Marcador> nuevos) =>
        !anteriores.SequenceEqual(nuevos);
}
