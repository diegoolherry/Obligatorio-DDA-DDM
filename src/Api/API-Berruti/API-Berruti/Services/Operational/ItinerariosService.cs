using API_Berruti.DTOs.Operational;
using API_Berruti.Models.Operational;
using API_Berruti.Repositories.Operational;
using API_Berruti.Services.Location;

namespace API_Berruti.Services.Operational;

// Arma itinerarios directos y de dos tramos para una fecha local. Reglas acordadas para MVP-003:
// ambos servicios salen en la fecha buscada, el transbordo es de 5 a 30 minutos en la misma parada
// y cada tramo necesita una tarifa vigente (la de VigenteDesde más reciente); si falta, no se ofrece.
// FIN-036: al buscar para hoy (hora de la zona configurada) no se ofrecen itinerarios cuya primera salida ya partió.
public class ItinerariosService(IBusquedaItinerariosRepository repository, TimeProvider reloj, ParametrosUbicacion parametros) : IItinerariosService, IItinerariosPeriodoService
{
    public const int TransbordoMinimoMinutos = 5;
    public const int TransbordoMaximoMinutos = 30;

    public async Task<IReadOnlyList<ItinerarioDto>> BuscarAsync(string? origenId, string? destinoId, DateOnly fecha)
    {
        var paradas = await ListarParadasValidadasAsync(origenId, destinoId);
        var dia = fecha.ToDateTime(TimeOnly.MinValue);
        var tramos = (await repository.ListarTramosAsync()).ToDictionary(t => t.Id);
        var tarifas = await repository.ListarTarifasVigentesAsync(dia);
        var servicios = await repository.ListarServiciosAsync(dia, dia.AddDays(1));
        var horasEstimadas = await ListarHorasEstimadasAsync(servicios);
        var itinerarios = Combinar(paradas, tramos, tarifas, servicios, horasEstimadas, origenId!, destinoId!, dia);
        return SinPartidas(itinerarios, dia);
    }

    // FIN-036: si la fecha buscada es hoy en la zona configurada, se descartan los itinerarios cuya primera salida ya partió
    // (Salida <= ahora). Las demás fechas no se filtran por hora. Las salidas del catálogo están en hora local.
    private List<ItinerarioDto> SinPartidas(List<ItinerarioDto> itinerarios, DateTime dia)
    {
        var ahora = TimeZoneInfo.ConvertTimeFromUtc(reloj.GetUtcNow().UtcDateTime, parametros.ZonaHoraria);
        return ahora.Date == dia ? itinerarios.Where(i => i.Salida > ahora).ToList() : itinerarios;
    }

    // Itinerarios ofrecidos en cualquier día de [desde, hasta]: una consulta de servicios y una de tarifas para todo el
    // período; las reglas de combinación son las mismas de BuscarAsync, aplicadas día por día en memoria.
    public async Task<IReadOnlyList<ItinerarioDto>> BuscarEnPeriodoAsync(string? origenId, string? destinoId, DateOnly desde, DateOnly hasta)
    {
        var paradas = await ListarParadasValidadasAsync(origenId, destinoId);
        var primero = desde.ToDateTime(TimeOnly.MinValue);
        var ultimo = hasta.ToDateTime(TimeOnly.MinValue);
        var tramos = (await repository.ListarTramosAsync()).ToDictionary(t => t.Id);
        var tarifas = await repository.ListarTarifasDelPeriodoAsync(primero, ultimo);
        var servicios = await repository.ListarServiciosAsync(primero, ultimo.AddDays(1));
        var horasEstimadas = await ListarHorasEstimadasAsync(servicios);
        var itinerarios = new List<ItinerarioDto>();
        for (var dia = primero; dia <= ultimo; dia = dia.AddDays(1))
            itinerarios.AddRange(Combinar(paradas, tramos, tarifas, servicios, horasEstimadas, origenId!, destinoId!, dia));
        return itinerarios;
    }

    private async Task<Dictionary<string, Parada>> ListarParadasValidadasAsync(string? origenId, string? destinoId)
    {
        if (string.IsNullOrWhiteSpace(origenId) || string.IsNullOrWhiteSpace(destinoId))
            throw new ArgumentException("El origen y el destino son obligatorios.");
        if (origenId == destinoId) throw new ArgumentException("El origen y el destino deben ser paradas distintas.");

        var paradas = (await repository.ListarParadasAsync()).ToDictionary(p => p.Id);
        if (!paradas.ContainsKey(origenId) || !paradas.ContainsKey(destinoId))
            throw new KeyNotFoundException("La parada de origen o de destino no existe.");
        return paradas;
    }

    // FIN-017 S6: una sola consulta por búsqueda con las salidas del catálogo de los servicios encontrados.
    private async Task<HashSet<(string SalidaId, int Orden)>> ListarHorasEstimadasAsync(IEnumerable<Servicio> servicios) =>
        (await repository.ListarHorasEstimadasAsync(servicios.Select(s => s.SalidaCatalogoId).OfType<string>().Distinct().ToList())).ToHashSet();

    // Los servicios y las tarifas pueden abarcar más de un día: la regla de cada día se aplica aquí, no en la consulta.
    private static List<ItinerarioDto> Combinar(Dictionary<string, Parada> paradas, Dictionary<string, Tramo> tramos,
        IEnumerable<Tarifa> tarifasCandidatas, IEnumerable<Servicio> servicios, HashSet<(string SalidaId, int Orden)> horasEstimadas, string origenId, string destinoId, DateTime dia)
    {
        var hasta = dia.AddDays(1);
        var tarifas = tarifasCandidatas
            .Where(t => t.VigenteDesde.Date <= dia && t.VigenteHasta.Date >= dia)
            .GroupBy(t => t.TramoId)
            .ToDictionary(g => g.Key, g => g.OrderByDescending(t => t.VigenteDesde).ThenBy(t => t.Id, StringComparer.Ordinal).First());

        var tramosOfrecibles = servicios
            .Where(s => s.Salida >= dia && s.Salida < hasta && tramos.ContainsKey(s.TramoId) && tarifas.ContainsKey(s.TramoId))
            .Select(s => (Servicio: s, Tramo: tramos[s.TramoId], Tarifa: tarifas[s.TramoId]))
            .ToList();

        var itinerarios = new List<ItinerarioDto>();
        foreach (var primero in tramosOfrecibles.Where(x => x.Tramo.OrigenId == origenId))
        {
            if (primero.Tramo.DestinoId == destinoId)
            {
                itinerarios.Add(Armar(paradas, horasEstimadas, [primero], null));
                continue;
            }
            foreach (var segundo in tramosOfrecibles.Where(x => x.Tramo.OrigenId == primero.Tramo.DestinoId && x.Tramo.DestinoId == destinoId))
            {
                var espera = segundo.Servicio.Salida - primero.Servicio.Llegada;
                if (espera.TotalMinutes < TransbordoMinimoMinutos || espera.TotalMinutes > TransbordoMaximoMinutos) continue;
                var transbordo = new TransbordoDto { Parada = Parada(paradas, primero.Tramo.DestinoId), Minutos = (int)espera.TotalMinutes };
                itinerarios.Add(Armar(paradas, horasEstimadas, [primero, segundo], transbordo));
            }
        }

        return itinerarios
            .OrderBy(i => i.Salida).ThenBy(i => i.Llegada).ThenBy(i => i.PrecioTotal)
            .ThenBy(i => string.Join("|", i.Tramos.Select(t => t.ServicioId)), StringComparer.Ordinal)
            .ToList();
    }

    private static ItinerarioDto Armar(Dictionary<string, Parada> paradas, HashSet<(string SalidaId, int Orden)> horasEstimadas,
        IReadOnlyList<(Servicio Servicio, Tramo Tramo, Tarifa Tarifa)> tramos, TransbordoDto? transbordo)
    {
        var detalle = tramos.Select((x, indice) => new TramoItinerarioDto
        {
            Orden = indice + 1,
            ServicioId = x.Servicio.Id,
            TramoId = x.Tramo.Id,
            Origen = Parada(paradas, x.Tramo.OrigenId),
            Destino = Parada(paradas, x.Tramo.DestinoId),
            Salida = x.Servicio.Salida,
            Llegada = x.Servicio.Llegada,
            Importe = x.Tarifa.Importe,
            PrecioEstimado = x.Tarifa.Estimada,
            SalidaEstimada = Estimada(horasEstimadas, x.Servicio, x.Servicio.OrdenEmbarque),
            LlegadaEstimada = Estimada(horasEstimadas, x.Servicio, x.Servicio.OrdenDesembarque),
            PoliticaAsiento = x.Servicio.PoliticaAsiento
        }).ToList();
        return new ItinerarioDto
        {
            Salida = detalle[0].Salida,
            Llegada = detalle[^1].Llegada,
            PrecioTotal = detalle.Sum(t => t.Importe),
            PrecioEstimado = detalle.Any(t => t.PrecioEstimado),
            SalidaEstimada = detalle[0].SalidaEstimada,
            LlegadaEstimada = detalle[^1].LlegadaEstimada,
            Transbordo = transbordo,
            Tramos = detalle
        };
    }

    // La hora de un servicio generado es la HoraSalida de su salida del catálogo en el orden de la parada; sin esos datos, no es estimada.
    private static bool Estimada(HashSet<(string SalidaId, int Orden)> horasEstimadas, Servicio servicio, int? orden) =>
        servicio.SalidaCatalogoId is not null && orden is not null && horasEstimadas.Contains((servicio.SalidaCatalogoId, orden.Value));

    private static ParadaDto Parada(Dictionary<string, Parada> paradas, string id) =>
        paradas.TryGetValue(id, out var parada) ? new ParadaDto { Id = parada.Id, Nombre = parada.Nombre } : new ParadaDto { Id = id };
}
