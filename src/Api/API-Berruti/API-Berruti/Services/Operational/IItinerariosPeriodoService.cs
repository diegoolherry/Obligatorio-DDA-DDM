using API_Berruti.DTOs.Operational;

namespace API_Berruti.Services.Operational;

// MVP-006: itinerarios que se ofrecen en un período (los abonos eligen por mes). Interfaz aparte para no ampliar
// IItinerariosService, que otros consumidores y dobles de prueba ya implementan.
public interface IItinerariosPeriodoService
{
    // Itinerarios de cualquier día de [desde, hasta], con las reglas de BuscarAsync, en una consulta de servicios.
    // Mismas excepciones que IItinerariosService.BuscarAsync.
    Task<IReadOnlyList<ItinerarioDto>> BuscarEnPeriodoAsync(string? origenId, string? destinoId, DateOnly desde, DateOnly hasta);
}
