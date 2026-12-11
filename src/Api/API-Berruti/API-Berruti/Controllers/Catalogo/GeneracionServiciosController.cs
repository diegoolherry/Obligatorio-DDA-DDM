using API_Berruti.DTOs.Catalogo;
using API_Berruti.Repositories.Administration;
using API_Berruti.Repositories.Catalogo;
using API_Berruti.Services.Catalogo;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using System.Security.Claims;

namespace API_Berruti.Controllers.Catalogo;

// Solo el administrador genera Servicios fechados desde el catálogo.
[ApiController, Route("api/administracion/catalogo/servicios"), Authorize(Roles = "Administrador")]
public class GeneracionServiciosController(IGeneracionServiciosService service, TimeProvider reloj) : ControllerBase
{
    [HttpPost]
    public async Task<ActionResult<ResultadoGeneracionDto>> Generar([FromBody] GenerarServiciosDto dto)
    {
        var actor = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (string.IsNullOrWhiteSpace(actor)) return Unauthorized();
        try { return Ok(await service.GenerarAsync(dto, actor, reloj.GetUtcNow().UtcDateTime)); }
        catch (ActorAdministrativoInexistenteException) { return Unauthorized(); }
        catch (ArgumentException e) { return BadRequest(e.Message); }
        catch (GeneracionNoPosibleException e) { return Conflict(e.Message); }
        catch (ContadorSalidasException e) { return Conflict(e.Message); }
        catch (GeneracionConcurrenteException e) { return Conflict(e.Message + " Volvé a intentarlo: la generación no duplica servicios."); }
    }
}
