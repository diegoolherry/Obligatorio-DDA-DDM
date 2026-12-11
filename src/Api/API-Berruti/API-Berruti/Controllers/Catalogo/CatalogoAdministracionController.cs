using API_Berruti.DTOs.Catalogo;
using API_Berruti.Repositories.Catalogo;
using API_Berruti.Services.Catalogo;
using System.Security.Claims;
using API_Berruti.Repositories.Administration;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace API_Berruti.Controllers.Catalogo;

// FIN-008: ABM del catálogo. Eliminar es una baja lógica: el elemento deja de mostrarse y de generar
// Servicios, y los Servicios ya generados se conservan.
// MVP-007-10: feriados, excepciones y salidas se auditan con el actor del token y la fecha UTC del servidor (sin actor: 401).
[ApiController, Route("api/administracion/catalogo"), Authorize(Roles = "Administrador")]
public class CatalogoAdministracionController(ICatalogoAdministracionService service, TimeProvider reloj) : ControllerBase
{
    [HttpGet] public async Task<ActionResult<CatalogoAdministracionDto>> Obtener() => Ok(await service.ObtenerAsync());

    [HttpPost("bloques")] public Task<ActionResult<BloqueAdministracionDto>> CrearBloque(BloqueEscrituraDto dto) =>
        Ejecutar(() => service.CrearBloqueAsync(dto), creado => CreatedAtAction(nameof(Obtener), creado));
    [HttpPut("bloques/{id}")] public Task<ActionResult<BloqueAdministracionDto>> ActualizarBloque(string id, BloqueEscrituraDto dto) =>
        Ejecutar(() => service.ActualizarBloqueAsync(id, dto), Ok);
    [HttpDelete("bloques/{id}")] public Task<IActionResult> EliminarBloque(string id) => Eliminar(() => service.EliminarBloqueAsync(id));

    [HttpPost("rutas")] public Task<ActionResult<RutaAdministracionDto>> CrearRuta(RutaEscrituraDto dto) =>
        Ejecutar(() => service.CrearRutaAsync(dto), creada => CreatedAtAction(nameof(Obtener), creada));
    [HttpPut("rutas/{id}")] public Task<ActionResult<RutaAdministracionDto>> ActualizarRuta(string id, RutaEscrituraDto dto) =>
        Ejecutar(() => service.ActualizarRutaAsync(id, dto), Ok);
    [HttpDelete("rutas/{id}")] public Task<IActionResult> EliminarRuta(string id) => Eliminar(() => service.EliminarRutaAsync(id));

    [HttpPost("salidas")] public Task<ActionResult<SalidaAdministracionDto>> CrearSalida(SalidaEscrituraDto dto) =>
        EjecutarAuditado((actor, fecha) => service.CrearSalidaAsync(dto, actor, fecha), creada => CreatedAtAction(nameof(Obtener), creada));
    [HttpPut("salidas/{id}")] public Task<ActionResult<SalidaAdministracionDto>> ActualizarSalida(string id, SalidaEscrituraDto dto) =>
        EjecutarAuditado((actor, fecha) => service.ActualizarSalidaAsync(id, dto, actor, fecha), Ok);
    [HttpDelete("salidas/{id}")] public Task<IActionResult> EliminarSalida(string id) => EliminarAuditado((actor, fecha) => service.EliminarSalidaAsync(id, actor, fecha));

    [HttpPost("feriados")] public Task<ActionResult<FeriadoDto>> CrearFeriado(FeriadoEscrituraDto dto) =>
        EjecutarAuditado((actor, fecha) => service.CrearFeriadoAsync(dto, actor, fecha), creado => CreatedAtAction(nameof(Obtener), creado));
    [HttpPut("feriados/{fecha}")] public Task<ActionResult<FeriadoDto>> ActualizarFeriado(DateOnly fecha, FeriadoEscrituraDto dto) =>
        EjecutarAuditado((actor, utc) => service.ActualizarFeriadoAsync(fecha, dto, actor, utc), Ok);
    [HttpDelete("feriados/{fecha}")] public Task<IActionResult> EliminarFeriado(DateOnly fecha) => EliminarAuditado((actor, utc) => service.EliminarFeriadoAsync(fecha, actor, utc));

    [HttpPost("excepciones")] public Task<ActionResult<ExcepcionAdministracionDto>> CrearExcepcion(ExcepcionEscrituraDto dto) =>
        EjecutarAuditado((actor, fecha) => service.CrearExcepcionAsync(dto, actor, fecha), creada => CreatedAtAction(nameof(Obtener), creada));
    [HttpPut("excepciones/{id}")] public Task<ActionResult<ExcepcionAdministracionDto>> ActualizarExcepcion(string id, ExcepcionEscrituraDto dto) =>
        EjecutarAuditado((actor, fecha) => service.ActualizarExcepcionAsync(id, dto, actor, fecha), Ok);
    [HttpDelete("excepciones/{id}")] public Task<IActionResult> EliminarExcepcion(string id) => EliminarAuditado((actor, fecha) => service.EliminarExcepcionAsync(id, actor, fecha));

    // El Service valida y lanza; acá se traduce cada caso esperado a su código HTTP.
    private async Task<ActionResult<T>> Ejecutar<T>(Func<Task<T>> accion, Func<T, ActionResult> exito)
    {
        try { return exito(await accion()); }
        catch (ArgumentException e) { return BadRequest(e.Message); }
        catch (KeyNotFoundException) { return NotFound(); }
        catch (CatalogoConflictoException e) { return Conflict(e.Message); }
        catch (CatalogoConcurrenteException e) { return Conflict(e.Message); }
    }

    // Sin claim de actor no se llama al Service (401); un actor que ya no existe también responde 401 y no escribe nada.
    private async Task<ActionResult<T>> EjecutarAuditado<T>(Func<string, DateTime, Task<T>> accion, Func<T, ActionResult> exito)
    {
        var actor = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (string.IsNullOrWhiteSpace(actor)) return Unauthorized();
        try { return await Ejecutar(() => accion(actor, reloj.GetUtcNow().UtcDateTime), exito); }
        catch (ActorAdministrativoInexistenteException) { return Unauthorized(); }
    }

    private async Task<IActionResult> EliminarAuditado(Func<string, DateTime, Task> accion)
    {
        var actor = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (string.IsNullOrWhiteSpace(actor)) return Unauthorized();
        try { return await Eliminar(() => accion(actor, reloj.GetUtcNow().UtcDateTime)); }
        catch (ActorAdministrativoInexistenteException) { return Unauthorized(); }
    }

    private async Task<IActionResult> Eliminar(Func<Task> accion)
    {
        try { await accion(); return NoContent(); }
        catch (KeyNotFoundException) { return NotFound(); }
        catch (CatalogoConcurrenteException e) { return Conflict(e.Message); }
    }
}
