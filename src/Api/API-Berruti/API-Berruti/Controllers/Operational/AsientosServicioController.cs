using API_Berruti.DTOs.Operational;
using API_Berruti.Services.Operational;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace API_Berruti.Controllers.Operational;

// Pública como la búsqueda de itinerarios: muestra disponibilidad, no reserva.
[ApiController, Route("api/servicios"), AllowAnonymous]
public class AsientosServicioController : ControllerBase
{
    private readonly IAsientosServicioService _service;

    public AsientosServicioController(IAsientosServicioService service)
    {
        _service = service;
    }

    [HttpGet("{servicioId}/asientos")]
    public async Task<ActionResult<AsientosServicioDto>> Consultar(string servicioId, CancellationToken cancellationToken = default)
    {
        try
        {
            return Ok(await _service.ConsultarAsync(servicioId, cancellationToken));
        }
        catch (ArgumentException exception)
        {
            return BadRequest(exception.Message);
        }
        catch (KeyNotFoundException exception)
        {
            return NotFound(exception.Message);
        }
        catch (ServicioSinPlanoAsientosException exception)
        {
            return Conflict(exception.Message);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception)
        {
            return StatusCode(StatusCodes.Status500InternalServerError, "Error interno del servidor");
        }
    }
}
