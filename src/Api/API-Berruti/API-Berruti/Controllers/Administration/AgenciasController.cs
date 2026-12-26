using System.Security.Claims;
using API_Berruti.DTOs.Administration;
using API_Berruti.Repositories.Administration;
using API_Berruti.Services.Administration;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace API_Berruti.Controllers.Administration;

// FIN-045-01: agencias y vínculo de cada vendedor con una.
[ApiController, Route("api/administracion"), Authorize(Roles = "Administrador")]
public sealed class AgenciasController(IAgenciasService service) : ControllerBase
{
    [HttpGet("agencias")]
    public async Task<ActionResult<IReadOnlyList<AgenciaDto>>> Listar(CancellationToken cancellationToken) =>
        Ok(await service.ListarAsync(cancellationToken));

    [HttpPost("agencias")]
    public Task<ActionResult<AgenciaDto>> Crear(AgenciaEscrituraDto solicitud, CancellationToken cancellationToken) =>
        Ejecutar(actor => service.CrearAsync(solicitud.Nombre, actor, cancellationToken),
            creada => CreatedAtAction(nameof(Listar), creada));

    [HttpPut("agencias/{agenciaId}")]
    public Task<ActionResult<AgenciaDto>> Renombrar(string agenciaId, AgenciaEscrituraDto solicitud, CancellationToken cancellationToken) =>
        Ejecutar(actor => service.RenombrarAsync(agenciaId, solicitud.Nombre, actor, cancellationToken), Ok);

    [HttpPut("usuarios/{identificadorPublico}/agencia")]
    public Task<ActionResult<VincularAgenciaRespuestaDto>> Vincular(string identificadorPublico, VincularAgenciaDto solicitud, CancellationToken cancellationToken) =>
        Ejecutar(actor => service.VincularAsync(identificadorPublico, solicitud.AgenciaId, actor, cancellationToken), Ok);

    // El Service lanza; acá se traduce cada caso esperado a su código HTTP, sin detalle de base de datos.
    private async Task<ActionResult<T>> Ejecutar<T>(Func<string, Task<T>> accion, Func<T, ActionResult> exito)
    {
        var actor = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (string.IsNullOrWhiteSpace(actor)) return Unauthorized();
        try { return exito(await accion(actor)); }
        catch (KeyNotFoundException) { return NotFound(); }
        catch (ActorAdministrativoInexistenteException) { return Unauthorized(); }
        catch (AgenciaNombreRepetidoException e) { return Conflicto("agenciaNombreRepetido", e.Message); }
        catch (CuentaNoVendedoraException e) { return Conflicto("cuentaNoVendedora", e.Message); }
        catch (Exception e) when (e is CatalogoEscrituraConcurrenteException or AsignacionRolConcurrenteException)
        {
            return Conflicto("cambioConcurrente", "Los datos cambiaron durante otra operación. Recargá y volvé a intentar.");
        }
    }

    private ConflictObjectResult Conflicto(string codigo, string mensaje) => Conflict(new { codigo, mensaje });
}
