using System.Security.Claims;
using API_Berruti.DTOs.Operational;
using API_Berruti.Services.Operational;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace API_Berruti.Controllers.Operational;

[ApiController, Route("api/intentos-compra"), Authorize(Roles = "Pasajero")]
public class IntentosCompraController : ControllerBase
{
    private readonly IIntentosCompraService _service;

    public IntentosCompraController(IIntentosCompraService service)
    {
        _service = service;
    }

    [HttpPost]
    public async Task<ActionResult<IniciarIntentoCompraResponseDto>> Crear(
        [FromBody] IniciarIntentoCompraRequestDto solicitud,
        CancellationToken cancellationToken = default)
    {
        var identificadorPublico = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (string.IsNullOrWhiteSpace(identificadorPublico)) return Unauthorized();
        if (solicitud is null) return BadRequest("La solicitud es obligatoria.");

        try
        {
            var creacion = await _service.CrearAsync(identificadorPublico, solicitud, cancellationToken);
            // Una clave de creación repetida devuelve el intento guardado: 200 en lugar de 201, mismo cuerpo.
            if (creacion.Reutilizado) return Ok(creacion.Intento);
            return CreatedAtAction(nameof(Consultar), new { intentoId = creacion.Intento.IntentoId }, creacion.Intento);
        }
        catch (ArgumentException exception)
        {
            return BadRequest(exception.Message);
        }
        catch (KeyNotFoundException)
        {
            return NotFound();
        }
        catch (AsientoSolicitadoNoDisponibleException exception)
        {
            return Conflict(exception.Message);
        }
        catch (ClaveCreacionReutilizadaException exception)
        {
            return Conflict(exception.Message);
        }
        catch (AsientoNoDisponibleException)
        {
            return Conflict("No se pudo reservar un asiento para el itinerario solicitado.");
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

    [HttpGet("{intentoId}")]
    public async Task<ActionResult<IniciarIntentoCompraResponseDto>> Consultar(
        string intentoId,
        CancellationToken cancellationToken = default)
    {
        var identificadorPublico = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (string.IsNullOrWhiteSpace(identificadorPublico)) return Unauthorized();

        try
        {
            return Ok(await _service.ConsultarAsync(identificadorPublico, intentoId, cancellationToken));
        }
        catch (ArgumentException exception)
        {
            return BadRequest(exception.Message);
        }
        catch (KeyNotFoundException)
        {
            return NotFound();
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

    [HttpPost("{intentoId}/cancelacion")]
    public async Task<IActionResult> Cancelar(string intentoId, CancellationToken cancellationToken = default)
    {
        var identificadorPublico = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (string.IsNullOrWhiteSpace(identificadorPublico)) return Unauthorized();
        try
        {
            return await _service.CancelarAsync(identificadorPublico, intentoId, cancellationToken)
                ? NoContent()
                : Conflict("No se puede cancelar una compra que tiene un pago en proceso, confirmado o incierto.");
        }
        catch (ArgumentException exception) { return BadRequest(exception.Message); }
        catch (KeyNotFoundException) { return NotFound(); }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
        catch (Exception) { return StatusCode(StatusCodes.Status500InternalServerError, "Error interno del servidor"); }
    }
}
