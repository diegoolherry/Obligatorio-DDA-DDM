using API_Berruti.DTOs.Operational;
using API_Berruti.Repositories.Administration;
using API_Berruti.Services.Operational;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using System.Globalization;
using System.Security.Claims;

namespace API_Berruti.Controllers.Operational;

[ApiController, Route("api/administracion/servicios"), Authorize(Roles = "Administrador")]
public class ServiciosController(IServiciosService service, TimeProvider reloj) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult<IReadOnlyList<ServicioDto>>> Listar([FromQuery] string? fecha = null)
    {
        if (fecha is null) return Ok(await service.ListarAsync());
        if (!DateOnly.TryParseExact(fecha, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var dia))
            return BadRequest("La fecha debe tener el formato yyyy-MM-dd.");
        return Ok(await service.ListarAsync(dia));
    }

    [HttpPost]
    public async Task<ActionResult<ServicioDto>> Crear(ServicioDto dto)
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
    public async Task<ActionResult<ServicioDto>> Actualizar(string id, ServicioDto dto)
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
        catch (Microsoft.EntityFrameworkCore.DbUpdateException) { return Conflict("No se pudo guardar porque otra operación está usando el mismo dato. Volvé a intentarlo."); }
    }
}
