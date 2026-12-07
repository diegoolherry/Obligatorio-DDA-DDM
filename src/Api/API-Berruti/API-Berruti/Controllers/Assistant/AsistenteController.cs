using System.Security.Claims;
using API_Berruti.DTOs.Assistant;
using API_Berruti.Services.Assistant;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace API_Berruti.Controllers.Assistant;

// FIN-022: el propietario de la conversación sale del token; una conversación ajena responde 404.
[ApiController, Route("api/asistente"), Authorize(Roles = "Pasajero")]
public sealed class AsistenteController(IAsistenteService servicio) : ControllerBase
{
    private const string MensajeNoDisponible = "El asistente no está disponible en este momento. Probá más tarde o usá Buscar itinerario.";

    [HttpPost("enviar")]
    public async Task<ActionResult<RespuestaAsistenteDto>> Enviar([FromBody] PreguntaAsistenteDto pregunta, CancellationToken cancellationToken = default)
    {
        var pasajeroId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (string.IsNullOrWhiteSpace(pasajeroId)) return Unauthorized();
        try
        {
            return Ok(await servicio.EnviarAsync(pasajeroId, pregunta, cancellationToken));
        }
        catch (ArgumentException error) { return BadRequest(error.Message); }
        catch (KeyNotFoundException error) { return NotFound(error.Message); }
        catch (AsistenteNoDisponibleException) { return NoDisponible(); }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
        catch (Exception) { return StatusCode(StatusCodes.Status500InternalServerError, "Error interno del servidor"); }
    }

    [HttpGet("historial/{conversacionId:guid}")]
    public async Task<ActionResult<IReadOnlyList<MensajeAsistenteDto>>> Historial(Guid conversacionId, CancellationToken cancellationToken = default)
    {
        var pasajeroId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (string.IsNullOrWhiteSpace(pasajeroId)) return Unauthorized();
        try
        {
            return Ok(await servicio.HistorialAsync(pasajeroId, conversacionId, cancellationToken));
        }
        catch (ArgumentException error) { return BadRequest(error.Message); }
        catch (KeyNotFoundException error) { return NotFound(error.Message); }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
        catch (Exception) { return StatusCode(StatusCodes.Status500InternalServerError, "Error interno del servidor"); }
    }

    private ObjectResult NoDisponible() => StatusCode(StatusCodes.Status502BadGateway, new { mensaje = MensajeNoDisponible });
}
