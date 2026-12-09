using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Globalization;
using Web_App.Models.Location;

namespace Web_App.Components.Ui;

// Lógica del mapa de viajes en curso que no depende de Leaflet, separada para probarla sin navegador (tests/WebMap).
public static class ViajesMapa
{
    /// <summary>Un marcador: número en la lista, servicio, posición y etiqueta ya codificada en HTML (Leaflet la inserta como HTML crudo).</summary>
    public sealed record Marcador(int Numero, string ServicioId, double Latitud, double Longitud, string Etiqueta);

    // Leaflet mide el ancho de la etiqueta con la plantilla, no con el texto real: una etiqueta larga se parte y se
    // superpone. Por eso el mapa muestra solo el número del viaje; ruta y servicio los identifica la lista numerada igual.
    public static string Etiqueta(int numero) => WebUtility.HtmlEncode(numero.ToString(CultureInfo.InvariantCulture));

    // Un marcador por viaje con coordenada válida; el número es la posición 1, 2, 3… del viaje en la lista (los omitidos dejan hueco).
    public static List<Marcador> Marcadores(IReadOnlyList<ViajeEnCursoDto> viajes) =>
        viajes.Select((v, i) => (Viaje: v, Numero: i + 1))
            .Where(x => CoordenadasMapa.EnRango(x.Viaje.Latitud, x.Viaje.Longitud))
            .Select(x => new Marcador(x.Numero, x.Viaje.ServicioId, (double)x.Viaje.Latitud, (double)x.Viaje.Longitud, Etiqueta(x.Numero)))
            .ToList();

    // Guid estable por servicio (MD5 del id en UTF-8): LeafletForBlazor conserva cada punto por su guid, así que al
    // volver al inicio sin recarga se sobrescriben los mismos puntos en vez de acumular otros.
    public static Guid GuidDe(string servicioId) => new(MD5.HashData(Encoding.UTF8.GetBytes(servicioId)));
}
