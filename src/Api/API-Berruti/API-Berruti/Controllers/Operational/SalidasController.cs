using System.Globalization;
using System.Security.Claims;
using API_Berruti.DTOs.Operational;
using API_Berruti.Repositories.Administration;
using API_Berruti.Services.Operational;
using API_Berruti.Services.Vehiculos;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace API_Berruti.Controllers.Operational;

// FIN-002 S9: el vehículo de una salida solo lo cambia el Administrador.
[ApiController, Route("api/administracion/salidas"), Authorize(Roles = "Administrador")]
public class SalidasController(ISalidasService service) : ControllerBase
{
    [HttpGet("vehiculos")]
    public async Task<ActionResult<IReadOnlyList<VehiculoDto>>> ListarVehiculos() => Ok(await service.ListarVehiculosAsync());

    // FIN-048: máximo de parados por modelo; vale para todas las salidas con ese vehículo.
    [HttpPut("vehiculos/{vehiculoId}/maximo-parados")]
    public async Task<ActionResult<VehiculoDto>> CambiarMaximoParados(string vehiculoId, MaximoParadosDto dto)
    {
        var actor = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (string.IsNullOrWhiteSpace(actor)) return Unauthorized();
        try { return Ok(await service.CambiarMaximoParadosAsync(vehiculoId, dto.MaximoParados!.Value, actor, DateTime.UtcNow)); }
        catch (KeyNotFoundException) { return NotFound(); }
        catch (ActorAdministrativoInexistenteException) { return Unauthorized(); }
        catch (ArgumentException e) { return BadRequest(e.Message); }
        catch (Exception e) when (e is CatalogoEscrituraConcurrenteException or DbUpdateException or System.Data.Common.DbException)
        { return Conflict("No se pudo guardar porque otra operación está usando el mismo dato. Volvé a intentarlo."); }
    }

    [HttpGet("")]
    public async Task<ActionResult<IReadOnlyList<SalidaVehiculoDto>>> Listar([FromQuery] string? fecha = null)
    {
        if (!DateOnly.TryParseExact(fecha, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var dia))
            return BadRequest("La fecha debe tener el formato yyyy-MM-dd.");
        return Ok(await service.ListarAsync(dia));
    }

    [HttpPut("{salidaId}/vehiculo")]
    public async Task<ActionResult<SalidaVehiculoDto>> CambiarVehiculo(string salidaId, CambioVehiculoDto dto)
    {
        try { return Ok(await service.CambiarVehiculoAsync(salidaId, dto.VehiculoId)); }
        catch (KeyNotFoundException) { return NotFound(); }
        catch (ArgumentException e) { return BadRequest(e.Message); }
        catch (VehiculoIncompatibleException e) { return Conflict(e.Message); }
        catch (ConfiguracionAsientosException e) { return Conflict(e.Message); }
        // La espera agotada del bloqueo FOR UPDATE de la salida (MySQL 1205) llega como DbException, no como DbUpdateException.
        catch (Exception e) when (e is DbUpdateException or System.Data.Common.DbException) { return Conflict("No se pudo guardar porque otra operación está usando el mismo dato. Volvé a intentarlo."); }
    }
}
