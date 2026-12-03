using System.Security.Claims;
using API_Berruti.DTOs.Operational;
using API_Berruti.Services.Operational;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace API_Berruti.Controllers.Operational;

// MVP-006: el pasajero consulta solo sus abonos; el propietario sale del token, nunca de la solicitud.
[ApiController, Route("api/abonos"), Authorize(Roles = "Pasajero")]
public sealed class AbonosController(IAbonosService service) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult<ListaAbonosPasajeroDto>> Listar(CancellationToken cancellationToken = default)
    {
        var identificadorPublico = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (string.IsNullOrWhiteSpace(identificadorPublico)) return Unauthorized();

        try
        {
            return Ok(await service.ListarPropiosAsync(identificadorPublico, cancellationToken));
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
