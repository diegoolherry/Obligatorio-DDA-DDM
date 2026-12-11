using API_Berruti.DTOs.Operational;
using API_Berruti.Repositories.Administration;
using API_Berruti.Services.Operational;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using System.Security.Claims;

namespace API_Berruti.Controllers.Operational;

[ApiController, Route("api/administracion/tarifas"), Authorize(Roles = "Administrador")]
public class TarifasController(ITarifasService service, TimeProvider reloj) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult<IReadOnlyList<TarifaDto>>> Listar() => Ok(await service.ListarAsync());

    [HttpPost]
    public async Task<ActionResult<TarifaDto>> Crear(TarifaDto dto)
    {
        var actor = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (string.IsNullOrWhiteSpace(actor)) return Unauthorized();
        try
        {
            var creada = await service.CrearAsync(dto, actor, reloj.GetUtcNow().UtcDateTime);
            return CreatedAtAction(nameof(Listar), creada);
        }
        catch (ArgumentException e) { return BadRequest(e.Message); }
        catch (ActorAdministrativoInexistenteException) { return Unauthorized(); }
    }

    [HttpPut("{id}")]
    public async Task<ActionResult<TarifaDto>> Actualizar(string id, TarifaDto dto)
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
    }
}
