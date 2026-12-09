using System.Security.Claims;
using API_Berruti.DTOs.Operational;
using API_Berruti.Repositories.Administration;
using API_Berruti.Services.Operational;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace API_Berruti.Controllers.Operational;

[ApiController, Route("api/administracion/paradas"), Authorize(Roles = "Administrador")]
public class ParadasController(IParadasService service, TimeProvider reloj) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult<IReadOnlyList<ParadaDto>>> Listar() => Ok(await service.ListarAsync());

    [HttpPost]
    public async Task<ActionResult<ParadaDto>> Crear(ParadaDto dto)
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
    public async Task<ActionResult<ParadaDto>> Actualizar(string id, ParadaDto dto)
    {
        var actor = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (string.IsNullOrWhiteSpace(actor)) return Unauthorized();
        try { return Ok(await service.ActualizarAsync(id, dto, actor, reloj.GetUtcNow().UtcDateTime)); }
        catch (ArgumentException) { return BadRequest("Los datos de la parada no son v\u00e1lidos."); }
        catch (KeyNotFoundException) { return NotFound(); }
        catch (ActorAdministrativoInexistenteException) { return Unauthorized(); }
        catch (CatalogoEscrituraConcurrenteException e) { return Conflict(e.Message + " Volvé a intentarlo."); }
    }

    [HttpDelete("{id}")]
    public async Task<IActionResult> Eliminar(string id)
    {
        try { await service.EliminarAsync(id); return NoContent(); }
        catch (KeyNotFoundException) { return NotFound(); }
        catch (Microsoft.EntityFrameworkCore.DbUpdateException) { return Conflict("No se puede eliminar una parada que ya pertenece a un tramo."); }
    }
}
