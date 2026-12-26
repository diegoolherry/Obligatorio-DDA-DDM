using System.Security.Claims;
using API_Berruti.DTOs.Administration;
using API_Berruti.Services.Operational;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace API_Berruti.Controllers.Operational;

// FIN-045-01: mostrador de agencia. Solo vendedores; el administrador no opera acá.
[ApiController, Route("api/mostrador"), Authorize(Roles = "Vendedor")]
public sealed class MostradorController(IMostradorService service) : ControllerBase
{
    [HttpGet("agencia")]
    public async Task<ActionResult<AgenciaDto>> Agencia(CancellationToken cancellationToken)
    {
        var identificadorPublico = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (string.IsNullOrWhiteSpace(identificadorPublico)) return Unauthorized();
        try
        {
            var vendedor = await service.AutorizarAsync(identificadorPublico, cancellationToken);
            return Ok(new AgenciaDto(vendedor.AgenciaId, vendedor.AgenciaNombre));
        }
        catch (VendedorNoAutorizadoException e)
        {
            return StatusCode(StatusCodes.Status403Forbidden, new { codigo = e.Codigo, mensaje = e.Message });
        }
    }
}
