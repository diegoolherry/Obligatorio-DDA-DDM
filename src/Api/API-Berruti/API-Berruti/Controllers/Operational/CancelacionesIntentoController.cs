using System.Security.Claims;
using API_Berruti.Services.Operational;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace API_Berruti.Controllers.Operational;

[ApiController, Route("api/intentos-compra/{intentoId}/cancelacion"), Authorize(Roles = "Pasajero")]
public sealed class CancelacionesIntentoController : ControllerBase
{
    private readonly ICancelacionesIntentoService _service;

    public CancelacionesIntentoController(ICancelacionesIntentoService service)
    {
        _service = service;
    }

    [HttpPost]
    public async Task<IActionResult> Cancelar(string intentoId, CancellationToken cancellationToken = default)
    {
        var identificadorPublico = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (string.IsNullOrWhiteSpace(identificadorPublico)) return Unauthorized();

        try
        {
            await _service.CancelarAsync(identificadorPublico, intentoId, cancellationToken);
            return NoContent();
        }
        catch (CancelacionIntentoNoPermitidaException exception)
        {
            return Conflict(exception.Message);
        }
        catch (CancelacionIntentoNoVerificadaException exception)
        {
            return StatusCode(StatusCodes.Status502BadGateway, exception.Message);
        }
        catch (ArgumentException exception)
        {
            return BadRequest(exception.Message);
        }
        catch (KeyNotFoundException)
        {
            return NotFound();
        }
        catch (UnauthorizedAccessException)
        {
            return Unauthorized();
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
