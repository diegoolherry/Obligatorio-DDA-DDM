using API_Berruti.DTOs.Operational;
using API_Berruti.Services.Operational;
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
        [FromQuery] string? origenId, [FromQuery] string? destinoId, CancellationToken cancellationToken = default) =>
        Ejecutar(() => service.ListarOpcionesAsync(origenId, destinoId, cancellationToken), cancellationToken);

    [HttpGet("asignaciones")]
    public Task<ActionResult<IReadOnlyList<AsignacionAbonosDto>>> Listar(
        [FromQuery] string? correoPasajero, CancellationToken cancellationToken = default) =>
        Ejecutar(() => service.ListarDePasajeroAsync(correoPasajero, cancellationToken), cancellationToken);

    [HttpPost("asignaciones")]
    public Task<ActionResult<AsignacionAbonosDto>> Asignar(
        [FromBody] AsignarAbonosRequestDto solicitud, CancellationToken cancellationToken = default) =>
        Ejecutar(() => service.AsignarAsync(solicitud, cancellationToken), cancellationToken, StatusCodes.Status201Created);

    [HttpPost("asignaciones/{id}/renovar")]
    public Task<ActionResult<AsignacionAbonosDto>> Renovar(
        string id, [FromBody] RenovarAbonosRequestDto solicitud, CancellationToken cancellationToken = default) =>
        Ejecutar(() => service.RenovarAsync(id, solicitud, cancellationToken), cancellationToken, StatusCodes.Status201Created);

    [HttpPost("asignaciones/{id}/suspender")]
    public Task<ActionResult<AsignacionAbonosDto>> Suspender(string id, CancellationToken cancellationToken = default) =>
        Ejecutar(() => service.SuspenderAsync(id, cancellationToken), cancellationToken);

    [HttpPost("asignaciones/{id}/reactivar")]
    public Task<ActionResult<AsignacionAbonosDto>> Reactivar(string id, CancellationToken cancellationToken = default) =>
        Ejecutar(() => service.ReactivarAsync(id, cancellationToken), cancellationToken);

    private async Task<ActionResult<T>> Ejecutar<T>(Func<Task<T>> accion, CancellationToken cancellationToken, int estado = StatusCodes.Status200OK)
    {
        try
        {
            var resultado = await accion();
            return estado == StatusCodes.Status200OK ? Ok(resultado) : StatusCode(estado, resultado);
        }
        catch (ArgumentException e) { return BadRequest(e.Message); }
        catch (KeyNotFoundException e) { return NotFound(e.Message); }
        catch (AbonoConflictoException e) { return Conflict(e.Message); }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
        catch (Exception) { return StatusCode(StatusCodes.Status500InternalServerError, "Error interno del servidor"); }
    }
}
