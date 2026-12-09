using API_Berruti.DTOs.Administration;
using API_Berruti.Repositories.Administration;
using API_Berruti.Services.Administration;
using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace API_Berruti.Controllers.Administration;

[ApiController, Route("api/administracion/usuarios"), Authorize(Roles = "Administrador")]
public sealed class UsuariosController(IUsuariosAdministracionService service) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult<IReadOnlyList<UsuarioDirectorioDto>>> Listar(CancellationToken cancellationToken) =>
        Ok(await service.ListarAsync(cancellationToken));

    [HttpPut("{identificadorPublico}/rol")]
    public async Task<ActionResult<AsignarRolRespuestaDto>> AsignarRol(string identificadorPublico, AsignarRolDto solicitud, CancellationToken cancellationToken)
    {
        var actor = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (string.IsNullOrWhiteSpace(actor)) return Unauthorized();

        try
        {
            return Ok(await service.AsignarRolAsync(identificadorPublico, solicitud.Rol, actor, cancellationToken));
        }
        catch (KeyNotFoundException)
        {
            return NotFound();
        }
        catch (ActorAdministrativoInexistenteException)
        {
            return Unauthorized();
        }
        catch (UltimoAdministradorException)
        {
            return Conflict();
        }
        catch (RolNoDisponibleException)
        {
            return Conflict();
        }
    }
}
