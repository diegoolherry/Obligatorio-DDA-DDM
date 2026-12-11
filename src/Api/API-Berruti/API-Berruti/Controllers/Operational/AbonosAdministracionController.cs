using API_Berruti.DTOs.Operational;
using API_Berruti.Services.Operational;
using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace API_Berruti.Controllers.Operational;

// MVP-006: el administrador asigna, renueva, suspende y reactiva conjuntos de abonos. Service valida y lanza;
// este controller traduce: ArgumentException → 400, KeyNotFoundException → 404, AbonoConflictoException → 409.
[ApiController, Route("api/administracion/abonos"), Authorize(Roles = "Administrador")]
public sealed class AbonosAdministracionController(IAbonosService service) : ControllerBase
{
    [HttpGet("opciones-itinerario")]
    public Task<ActionResult<IReadOnlyList<OpcionItinerarioAbonoDto>>> Opciones(
        [FromQuery] string? origenId, [FromQuery] string? destinoId, [FromQuery] string? mes, CancellationToken cancellationToken = default) =>
        Ejecutar(() => service.ListarOpcionesAsync(origenId, destinoId, mes, cancellationToken), cancellationToken);

    [HttpGet("asignaciones")]
    public Task<ActionResult<IReadOnlyList<AsignacionAbonosDto>>> Listar(
        [FromQuery] string? correoPasajero, CancellationToken cancellationToken = default) =>
        Ejecutar(() => service.ListarDePasajeroAsync(correoPasajero, cancellationToken), cancellationToken);

    [HttpPost("asignaciones")]
    public Task<ActionResult<AsignacionAbonosDto>> Asignar(
        [FromBody] AsignarAbonosRequestDto solicitud, CancellationToken cancellationToken = default) =>
        EjecutarAdministrativo(actor => service.AsignarAsync(solicitud, actor, cancellationToken), cancellationToken, Creado);

    [HttpPost("asignaciones/{id}/renovar")]
    public Task<ActionResult<AsignacionAbonosDto>> Renovar(
        string id, [FromBody] RenovarAbonosRequestDto solicitud, CancellationToken cancellationToken = default) =>
        EjecutarAdministrativo(actor => service.RenovarAsync(id, solicitud, actor, cancellationToken), cancellationToken, Creado);

    [HttpPost("asignaciones/{id}/suspender")]
    public Task<ActionResult<AsignacionAbonosDto>> Suspender(string id, CancellationToken cancellationToken = default) =>
        EjecutarAdministrativo(actor => service.SuspenderAsync(id, actor, cancellationToken), cancellationToken);

    [HttpPost("asignaciones/{id}/reactivar")]
    public Task<ActionResult<AsignacionAbonosDto>> Reactivar(string id, CancellationToken cancellationToken = default) =>
        EjecutarAdministrativo(actor => service.ReactivarAsync(id, actor, cancellationToken), cancellationToken);

    // 201 con Location al listado del pasajero, que incluye el conjunto nuevo (no hay consulta por identificador).
    // Asignar y renovar usan la misma respuesta.
    private ActionResult<AsignacionAbonosDto> Creado(AsignacionAbonosDto conjunto) =>
        Created(Url.Action(nameof(Listar), new { correoPasajero = conjunto.CorreoPasajero })!, conjunto);

    private Task<ActionResult<T>> EjecutarAdministrativo<T>(Func<string, Task<T>> accion, CancellationToken cancellationToken,
        Func<T, ActionResult<T>>? exito = null)
    {
        var actor = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (string.IsNullOrWhiteSpace(actor)) return Task.FromResult<ActionResult<T>>(Unauthorized());
        return Ejecutar(() => accion(actor), cancellationToken, exito);
    }

    private async Task<ActionResult<T>> Ejecutar<T>(Func<Task<T>> accion, CancellationToken cancellationToken, Func<T, ActionResult<T>>? exito = null)
    {
        try
        {
            var resultado = await accion();
            return exito is null ? Ok(resultado) : exito(resultado);
        }
        catch (ArgumentException e) { return BadRequest(e.Message); }
        catch (KeyNotFoundException e) { return NotFound(e.Message); }
        catch (AbonoConflictoException e) { return Conflict(e.Message); }
        catch (UnauthorizedAccessException e) { return Unauthorized(e.Message); }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
        catch (Exception) { return StatusCode(StatusCodes.Status500InternalServerError, "Error interno del servidor"); }
    }
}
