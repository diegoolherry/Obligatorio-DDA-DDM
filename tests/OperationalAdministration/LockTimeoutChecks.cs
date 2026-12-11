using System.Security.Claims;
using API_Berruti.Controllers.Operational;
using API_Berruti.DTOs.Operational;
using API_Berruti.Repositories.Administration;
using API_Berruti.Services.Operational;
using Microsoft.AspNetCore.Mvc;

// MVP-007-08 (S165): errores de escritura del catálogo en paradas, tramos, servicios y tarifas.
//  - El actor del token inexistente responde 401 (POST y PUT), nunca 500 ni 404.
//  - «Parada/tramo/... inexistente» sigue siendo 404.
//  - Solo CatalogoEscrituraConcurrenteException (concurrencia, 1205, 1213, duplicado) responde el 409 «otra operación»;
//    un DbUpdateException cualquiera (por ejemplo, una falla al escribir la auditoría) no se disfraza de 409.
// FIN-012: el DELETE con DbUpdateException sigue respondiendo 409.
internal static class LockTimeoutChecks
{
    public static async Task RunAsync(Action<bool, string> check)
    {
        var contexto = new ControllerContext
        {
            HttpContext = new Microsoft.AspNetCore.Http.DefaultHttpContext
            {
                User = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, "admin-publico")], "test"))
            }
        };
        var actorFaltante = new ActorAdministrativoInexistenteException();
        var concurrencia = new CatalogoEscrituraConcurrenteException(new InvalidOperationException("bloqueo"));

        var paradas = new ServicioParadas();
        var tramos = new ServicioTramos();
        var servicios = new ServicioServicios();
        var tarifas = new ServicioTarifas();
        var casos = new (string Nombre, Func<Exception?, Task<IActionResult?>> Crear, Func<Exception?, Task<IActionResult?>> Actualizar)[]
        {
            ("parada", async e => { paradas.Error = e; return (await new ParadasController(paradas, TimeProvider.System) { ControllerContext = contexto }.Crear(new ParadaDto { Nombre = "X" })).Result; },
                       async e => { paradas.Error = e; return (await new ParadasController(paradas, TimeProvider.System) { ControllerContext = contexto }.Actualizar("p1", new ParadaDto { Nombre = "X" })).Result; }),
            ("tramo", async e => { tramos.Error = e; return (await new TramosController(tramos, TimeProvider.System) { ControllerContext = contexto }.Crear(new TramoDto())).Result; },
                      async e => { tramos.Error = e; return (await new TramosController(tramos, TimeProvider.System) { ControllerContext = contexto }.Actualizar("t1", new TramoDto())).Result; }),
            ("servicio", async e => { servicios.Error = e; return (await new ServiciosController(servicios, TimeProvider.System) { ControllerContext = contexto }.Crear(new ServicioDto())).Result; },
                         async e => { servicios.Error = e; return (await new ServiciosController(servicios, TimeProvider.System) { ControllerContext = contexto }.Actualizar("s1", new ServicioDto())).Result; }),
            ("tarifa", async e => { tarifas.Error = e; return (await new TarifasController(tarifas, TimeProvider.System) { ControllerContext = contexto }.Crear(new TarifaDto())).Result; },
                       async e => { tarifas.Error = e; return (await new TarifasController(tarifas, TimeProvider.System) { ControllerContext = contexto }.Actualizar("f1", new TarifaDto())).Result; })
        };
        var eliminaciones = new (string Nombre, Func<Exception?, Task<IActionResult>> Eliminar)[]
        {
            ("tramo", async e => { tramos.Error = e; return await new TramosController(tramos, TimeProvider.System) { ControllerContext = contexto }.Eliminar("t1"); }),
            ("servicio", async e => { servicios.Error = e; return await new ServiciosController(servicios, TimeProvider.System) { ControllerContext = contexto }.Eliminar("s1"); }),
            ("tarifa", async e => { tarifas.Error = e; return await new TarifasController(tarifas, TimeProvider.System) { ControllerContext = contexto }.Eliminar("f1"); })
        };
        foreach (var (nombre, eliminar) in eliminaciones)
        {
            check(await eliminar(actorFaltante) is UnauthorizedResult, $"MVP-007-10 DELETE {nombre} con actor inexistente responde 401");
            check(await eliminar(new KeyNotFoundException()) is NotFoundResult, $"MVP-007-10 DELETE {nombre} inexistente sigue respondiendo 404");
            check(await eliminar(concurrencia) is ConflictObjectResult, $"MVP-007-10 DELETE {nombre} con concurrencia real responde 409");
            // La tarifa no tenía este catch (nada la referencia): el borrado de una tarifa no cambia.
            if (nombre != "tarifa")
                check(await eliminar(new Microsoft.EntityFrameworkCore.DbUpdateException()) is ConflictObjectResult,
                    $"MVP-007-10 DELETE {nombre} con DbUpdateException (clave foránea) sigue respondiendo 409");
        }
        foreach (var (nombre, crear, actualizar) in casos)
        {
            check(await crear(actorFaltante) is UnauthorizedResult, $"MVP-007-08 POST {nombre} con actor inexistente responde 401");
            check(await actualizar(actorFaltante) is UnauthorizedResult, $"MVP-007-08 PUT {nombre} con actor inexistente responde 401");
            check(await actualizar(new KeyNotFoundException()) is NotFoundResult, $"MVP-007-08 PUT {nombre} inexistente sigue respondiendo 404");
            check(await actualizar(concurrencia) is ConflictObjectResult, $"MVP-007-08 PUT {nombre} con concurrencia real responde 409");
            var otra = new Microsoft.EntityFrameworkCore.DbUpdateException();
            var propagada = await Propaga(() => actualizar(otra), otra);
            check(propagada, $"MVP-007-08 PUT {nombre} con un DbUpdateException cualquiera no responde 409 (llega como 500 genérico)");
        }

        var controlador = new ParadasController(paradas, TimeProvider.System) { ControllerContext = contexto };
        paradas.Error = new Microsoft.EntityFrameworkCore.DbUpdateException();
        check(await controlador.Eliminar("p1") is ConflictObjectResult, "FIN-012 DELETE parada con DbUpdateException responde 409");
    }

    private static async Task<bool> Propaga(Func<Task<IActionResult?>> accion, Exception esperada)
    {
        try { await accion(); return false; }
        catch (Exception e) { return ReferenceEquals(e, esperada); }
    }

    private abstract class Falla
    {
        public Exception? Error { get; set; }
        protected Task<T> Lanzar<T>() => Error is null ? Task.FromException<T>(new NotSupportedException()) : Task.FromException<T>(Error);
    }

    private sealed class ServicioParadas : Falla, IParadasService
    {
        public Task<IReadOnlyList<ParadaDto>> ListarAsync() => throw new NotSupportedException();
        public Task<ParadaDto> CrearAsync(ParadaDto dto, string actor, DateTime fechaUtc) => Lanzar<ParadaDto>();
        public Task<ParadaDto> ActualizarAsync(string id, ParadaDto dto, string actor, DateTime fechaUtc) => Lanzar<ParadaDto>();
        public Task EliminarAsync(string id) => Lanzar<object>();
    }

    private sealed class ServicioTramos : Falla, ITramosService
    {
        public Task<IReadOnlyList<TramoDto>> ListarAsync() => throw new NotSupportedException();
        public Task<TramoDto> CrearAsync(TramoDto dto, string actor, DateTime fechaUtc) => Lanzar<TramoDto>();
        public Task<TramoDto> ActualizarAsync(string id, TramoDto dto, string actor, DateTime fechaUtc) => Lanzar<TramoDto>();
        public Task EliminarAsync(string id, string actor, DateTime fechaUtc) => Lanzar<object>();
    }

    private sealed class ServicioServicios : Falla, IServiciosService
    {
        public Task<IReadOnlyList<ServicioDto>> ListarAsync(DateOnly? dia = null) => throw new NotSupportedException();
        public Task<ServicioDto> CrearAsync(ServicioDto dto, string actor, DateTime fechaUtc) => Lanzar<ServicioDto>();
        public Task<ServicioDto> ActualizarAsync(string id, ServicioDto dto, string actor, DateTime fechaUtc) => Lanzar<ServicioDto>();
        public Task EliminarAsync(string id, string actor, DateTime fechaUtc) => Lanzar<object>();
    }

    private sealed class ServicioTarifas : Falla, ITarifasService
    {
        public Task<IReadOnlyList<TarifaDto>> ListarAsync() => throw new NotSupportedException();
        public Task<TarifaDto> CrearAsync(TarifaDto dto, string actor, DateTime fechaUtc) => Lanzar<TarifaDto>();
        public Task<TarifaDto> ActualizarAsync(string id, TarifaDto dto, string actor, DateTime fechaUtc) => Lanzar<TarifaDto>();
        public Task EliminarAsync(string id, string actor, DateTime fechaUtc) => Lanzar<object>();
    }
}
