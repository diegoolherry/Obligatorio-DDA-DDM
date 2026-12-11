using API_Berruti.DTOs.Operational;
using API_Berruti.Repositories.Administration;
using API_Berruti.Services.Operational;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using System.Security.Claims;

namespace API_Berruti.Controllers.Operational;

[ApiController, Route("api/administracion/tramos"), Authorize(Roles = "Administrador")]
public class TramosController(ITramosService service, TimeProvider reloj) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult<IReadOnlyList<TramoDto>>> Listar() => Ok(await service.ListarAsync());

    [HttpPost]
    public async Task<ActionResult<TramoDto>> Crear(TramoDto dto)
    {
        var actor = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (string.IsNullOrWhiteSpace(actor)) return Unauthorized();
        try
        {
            var creado = await service.CrearAsync(dto, actor, reloj.GetUtcNow().UtcDateTime);
            return CreatedAtAction(nameof(Listar), creado);
        }
        catch (ArgumentException e) { return BadRequest(e.Message); }
        catch (ActorAdministrativoInexistenteException) { return Unauthorized(); }
    }

    [HttpPut("{id}")]
    public async Task<ActionResult<TramoDto>> Actualizar(string id, TramoDto dto)
    {
        var actor = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (string.IsNullOrWhiteSpace(actor)) return Unauthorized();
        try { return Ok(await service.ActualizarAsync(id, dto, actor, reloj.GetUtcNow().UtcDateTime)); }
        catch (KeyNotFoundException) { return NotFound(); }
        catch (ArgumentException e) { return BadRequest(e.Message); }
        catch (ActorAdministrativoInexistenteException) { return Unauthorized(); }
        catch (CatalogoEscrituraConcurrenteException e) { return Conflict(e.Message + " Volvé a intentarlo."); }
    }

    [HttpDelete("{id}")]
    public async Task<IActionResult> Eliminar(string id)
    {
        var actor = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (string.IsNullOrWhiteSpace(actor)) return Unauthorized();
        try { await service.EliminarAsync(id, actor, reloj.GetUtcNow().UtcDateTime); return NoContent(); }
        catch (KeyNotFoundException) { return NotFound(); }
        catch (ActorAdministrativoInexistenteException) { return Unauthorized(); }
        catch (CatalogoEscrituraConcurrenteException e) { return Conflict(e.Message + " Volvé a intentarlo."); }
        catch (Microsoft.EntityFrameworkCore.DbUpdateException) { return Conflict("No se puede eliminar un tramo utilizado por otros datos."); }
    }
}
