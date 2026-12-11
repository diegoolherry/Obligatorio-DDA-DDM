using API_Berruti.DTOs.Location;
using API_Berruti.Services.Location;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace API_Berruti.Controllers.Location;

// Mapa público del inicio (FIN-029): no requiere sesión, igual que el catálogo de horarios.
[ApiController, Route("api/mapa"), AllowAnonymous]
public class MapaPublicoController(IUbicacionService service) : ControllerBase
{
    // Servicios en curso con una posición reciente del cobrador, con su última posición.
    [HttpGet("viajes")]
    public async Task<ActionResult<List<ViajeEnCursoDto>>> ListarViajes() => Ok(await service.ListarViajesEnCursoAsync());
}
