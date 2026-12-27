using System.Globalization;
using API_Berruti.DTOs.Operational;
using API_Berruti.Services.Operational;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace API_Berruti.Controllers.Operational;

// Búsqueda pública: el pasajero consulta itinerarios sin sesión; la compra exigirá autenticación.
[ApiController, Route("api/itinerarios"), AllowAnonymous]
public class ItinerariosController(IItinerariosService service, IDisponibilidadViajesService? disponibilidad = null) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult<IReadOnlyList<ItinerarioDto>>> Buscar(
        [FromQuery] string? origenId, [FromQuery] string? destinoId, [FromQuery] string? fecha)
    {
        if (!DateOnly.TryParseExact(fecha, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var dia))
            return BadRequest("La fecha es obligatoria y debe tener el formato yyyy-MM-dd.");
        try
        {
            var itinerarios = await service.BuscarAsync(origenId, destinoId, dia);
            // FIN-048: solo la búsqueda pública informa la disponibilidad; la reserva y la cotización usan la misma oferta sin ella.
            if (disponibilidad is not null) await disponibilidad.MarcarAsync(itinerarios, HttpContext?.RequestAborted ?? default);
            return Ok(itinerarios);
        }
        catch (KeyNotFoundException e) { return NotFound(e.Message); }
        catch (ArgumentException e) { return BadRequest(e.Message); }
    }
}
