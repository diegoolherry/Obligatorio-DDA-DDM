using API_Berruti.DTOs.Operational;
using API_Berruti.Repositories.Operational;

namespace API_Berruti.Services.Operational;

public interface IDisponibilidadViajesService
{
    // Marca en cada tramo ofrecido si solo quedan lugares parados o si está completo. No reserva nada.
    Task MarcarAsync(IReadOnlyList<ItinerarioDto> itinerarios, CancellationToken cancellationToken = default);
}

// FIN-048: la misma regla de la reserva. Un asiento libre en todo el tramo: sin marca; si no, lugar parado bajo el máximo en
// cada segmento: soloParados; si no, completo. Sin asientos numerados manda la capacidad del servicio.
public sealed class DisponibilidadViajesService(IDisponibilidadViajesRepository repository, TimeProvider reloj) : IDisponibilidadViajesService
{
    public async Task MarcarAsync(IReadOnlyList<ItinerarioDto> itinerarios, CancellationToken cancellationToken = default)
    {
        var tramos = itinerarios.SelectMany(i => i.Tramos).ToList();
        if (tramos.Count == 0) return;
        var ocupacion = await repository.LeerAsync(tramos.Select(t => t.ServicioId).Distinct().ToList(), reloj.GetUtcNow().UtcDateTime, cancellationToken);
        var asientos = ocupacion.Asientos.ToLookup(a => a.SalidaId);
        var inventario = ocupacion.Inventario.ToLookup(a => a.SalidaId, a => a.NumeroAsiento);
        var parados = ocupacion.Parados.ToLookup(p => p.SalidaId, p => (p.Embarque, p.Desembarque));
        var porServicio = new Dictionary<string, DisponibilidadTramo?>(StringComparer.Ordinal);
        foreach (var servicio in ocupacion.Servicios)
        {
            if (servicio.PoliticaAsiento == Models.Operational.PoliticaAsiento.SinAsiento)
            {
                porServicio[servicio.Id] = ocupacion.Cupo.GetValueOrDefault(servicio.Id) >= servicio.Capacidad ? DisponibilidadTramo.Completo : null;
                continue;
            }
            if (servicio.SalidaId is not { } salidaId || servicio.OrdenEmbarque is not { } embarque || servicio.OrdenDesembarque is not { } desembarque)
                continue;
            var ocupados = DisponibilidadAsientos.Ocupados(salidaId, asientos[salidaId], embarque, desembarque);
            if (inventario[salidaId].Any(numero => !ocupados.Contains(numero))) continue;
            porServicio[servicio.Id] = DisponibilidadAsientos.PicoParados(parados[salidaId].ToList(), embarque, desembarque)
                < ocupacion.Maximos.GetValueOrDefault(salidaId)
                ? DisponibilidadTramo.SoloParados
                : DisponibilidadTramo.Completo;
        }
        foreach (var tramo in tramos) tramo.Disponibilidad = porServicio.GetValueOrDefault(tramo.ServicioId);
    }
}
