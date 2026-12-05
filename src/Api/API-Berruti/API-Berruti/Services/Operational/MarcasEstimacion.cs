using API_Berruti.DTOs.Operational;
using API_Berruti.Models.Operational;

namespace API_Berruti.Services.Operational;

// FIN-017 S5/S6: deriva las marcas de estimación de un itinerario reconstruido desde el intento guardado, que no las persiste.
// El precio es estimado si el importe guardado coincide con una tarifa estimada vigente ese día para el tramo;
// una hora es estimada si la HoraSalida de la salida del catálogo del servicio, en el orden de la parada, está marcada.
public static class MarcasEstimacion
{
    public static void Aplicar(ItinerarioDto itinerario, IReadOnlyDictionary<string, Servicio> servicios,
        IReadOnlySet<(string SalidaId, int Orden)> horasEstimadas, IEnumerable<Tarifa> tarifasEstimadas)
    {
        var tarifas = tarifasEstimadas.Where(t => t.Estimada).ToList();
        foreach (var tramo in itinerario.Tramos)
        {
            servicios.TryGetValue(tramo.ServicioId, out var servicio);
            tramo.SalidaEstimada = EsEstimada(horasEstimadas, servicio, servicio?.OrdenEmbarque);
            tramo.LlegadaEstimada = EsEstimada(horasEstimadas, servicio, servicio?.OrdenDesembarque);
            tramo.PrecioEstimado = tarifas.Any(t => t.TramoId == tramo.TramoId && t.Importe == tramo.Importe &&
                t.VigenteDesde.Date <= tramo.Salida.Date && t.VigenteHasta.Date >= tramo.Salida.Date);
        }
        if (itinerario.Tramos.Count == 0) return;
        var ordenados = itinerario.Tramos.OrderBy(t => t.Orden).ToList();
        itinerario.PrecioEstimado = ordenados.Any(t => t.PrecioEstimado);
        itinerario.SalidaEstimada = ordenados[0].SalidaEstimada;
        itinerario.LlegadaEstimada = ordenados[^1].LlegadaEstimada;
    }

    private static bool EsEstimada(IReadOnlySet<(string SalidaId, int Orden)> horasEstimadas, Servicio? servicio, int? orden) =>
        servicio?.SalidaCatalogoId is not null && orden is not null && horasEstimadas.Contains((servicio.SalidaCatalogoId, orden.Value));
}
