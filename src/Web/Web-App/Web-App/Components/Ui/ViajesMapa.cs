using System.Globalization;
using OpenLayers.Blazor;
using Web_App.Models.Location;

namespace Web_App.Components.Ui;

// Lógica del mapa de viajes en curso que no depende del navegador, separada para probarla sin él (tests/WebMap).
public static class ViajesMapa
{
    /// <summary>Un marcador: número en la lista, servicio y posición.</summary>
    public sealed record Marcador(int Numero, string ServicioId, double Latitud, double Longitud)
    {
        /// <summary>Texto del marcador: el número del viaje en la lista numerada.</summary>
        public string Etiqueta => Numero.ToString(CultureInfo.InvariantCulture);
    }

    // Un marcador por viaje con coordenada válida; el número es la posición 1, 2, 3… del viaje en la lista (los omitidos dejan hueco).
    public static List<Marcador> Marcadores(IReadOnlyList<ViajeEnCursoDto> viajes) =>
        viajes.Select((v, i) => (Viaje: v, Numero: i + 1))
            .Where(x => CoordenadasMapa.EnRango(x.Viaje.Latitud, x.Viaje.Longitud))
            .Select(x => new Marcador(x.Numero, x.Viaje.ServicioId, (double)x.Viaje.Latitud, (double)x.Viaje.Longitud))
            .ToList();

    // OpenLayers usa (longitud, latitud), al revés que LeafletForBlazor.
    public static Coordinate Coordenada(Marcador m) => new(m.Longitud, m.Latitud);
}
