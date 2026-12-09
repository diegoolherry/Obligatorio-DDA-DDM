using System.Reflection;
using System.Security.Claims;
using API_Berruti.Controllers.Catalogo;
using API_Berruti.DTOs.Catalogo;
using API_Berruti.Models.Catalogo;
using API_Berruti.Repositories.Administration;
using API_Berruti.Repositories.Catalogo;
using API_Berruti.Services.Catalogo;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

// MVP-007-10: feriados, excepciones y salidas de CatalogoAdministracionController se auditan en la misma escritura
// (actor autenticado + fecha UTC del servidor); sin cambios no hay evento; actor ausente o inexistente responde 401.
internal static class CatalogAuditChecks
{
    private const string Actor = "actor-publico-test";
    private static readonly DateTimeOffset Ahora = new(2031, 5, 12, 10, 30, 0, TimeSpan.Zero);
    private static readonly DateOnly Dia = new(2026, 11, 23);

    public static async Task RunAsync(string json, Action<bool, string> check)
    {
        var reloj = new RelojFijo(Ahora);
        var fecha = Ahora.UtcDateTime;
        await ServicioYReloj(check, reloj, fecha);
        await Auditoria(json, check, reloj, fecha);
        await ActorInexistente(json, check, reloj);
    }

    // The controller never reads the actor or the date from the request: the claim and the injected clock go to the service.
    private static async Task ServicioYReloj(Action<bool, string> check, TimeProvider reloj, DateTime fecha)
    {
        foreach (var (nombre, ejecutar) in Acciones())
        {
            var sinClaim = DispatchProxy.Create<ICatalogoAdministracionService, ProxyContador>();
            var respuesta = await ejecutar(AuditControllers.Create(sinClaim, reloj, actor: null));
            check(respuesta is UnauthorizedResult && ((ProxyContador)sinClaim).Llamadas == 0, $"MVP-007-10 {nombre} without an actor claim returns 401 before calling the service");

            var conClaim = DispatchProxy.Create<ICatalogoAdministracionService, ProxyContador>();
            await ejecutar(AuditControllers.Create(conClaim, reloj, Actor));
            var args = ((ProxyContador)conClaim).UltimosArgumentos;
            check(((ProxyContador)conClaim).Llamadas == 1 && args is { Length: >= 3 } && Equals(args[^2], Actor) && Equals(args[^1], fecha),
                $"MVP-007-10 {nombre} forwards the authenticated actor and the server UTC date");
        }
    }

    private static async Task Auditoria(string json, Action<bool, string> check, TimeProvider reloj, DateTime fecha)
    {
        var datos = Catalog.Data(Catalog.Build(json));
        var repo = new MemoryAdministracionRepository(datos);
        var c = AuditControllers.Create(new CatalogoAdministracionService(new MemoryCatalogoRepository(datos), repo), reloj, Actor);
        AuditoriaCatalogo Esperada(string accion, string recurso, string objetivo, string detalle) => new(Actor, fecha, accion, recurso, objetivo, detalle);
        bool Ultima(AuditoriaCatalogo esperada, int total) => repo.Auditorias.Count == total && repo.Auditorias[^1] == esperada;

        // Feriados.
        await c.CrearFeriado(new() { Fecha = Dia, Nombre = "Feriado de auditoria" });
        check(Ultima(Esperada("crear", "feriado", "2026-11-23", "Feriado creado"), 1), "creating a feriado records one audit event with actor, UTC date and yyyy-MM-dd target");
        await c.CrearFeriado(new() { Fecha = Dia, Nombre = "Duplicado" });
        await c.CrearFeriado(new() { Nombre = "Sin fecha" });
        check(repo.Auditorias.Count == 1, "rejected feriado creations (409, 400) record no audit event");
        await c.ActualizarFeriado(Dia, new() { Nombre = "Renombrado" });
        check(Ultima(Esperada("actualizar", "feriado", "2026-11-23", "Feriado actualizado"), 2), "updating a feriado records an actualizar event");
        var guardados = repo.Saves;
        var igual = await c.ActualizarFeriado(Dia, new() { Nombre = "Renombrado" });
        check(igual.Result is OkObjectResult && repo.Auditorias.Count == 2 && repo.Saves == guardados, "updating a feriado with the stored values writes nothing and records no event");
        await c.EliminarFeriado(Dia);
        check(Ultima(Esperada("eliminar", "feriado", "2026-11-23", "Feriado eliminado"), 3), "deleting a feriado records an eliminar event");
        await c.EliminarFeriado(Dia);
        check(repo.Auditorias.Count == 3, "deleting a missing feriado (404) records no event");

        // Excepciones.
        ExcepcionEscrituraDto Excepcion(string motivo) => new() { Desde = Dia, Hasta = Dia, Tipo = TipoExcepcion.SinServicio, Motivo = motivo };
        var creada = ((await c.CrearExcepcion(Excepcion("Paro"))).Result as CreatedAtActionResult)?.Value as ExcepcionAdministracionDto;
        check(creada is not null && Ultima(Esperada("crear", "excepcion", creada.Id, "Excepcion de calendario creada"), 4), "creating an exception records a crear event targeting its id");
        await c.CrearExcepcion(Excepcion(""));
        check(repo.Auditorias.Count == 4, "a rejected exception creation (400) records no event");
        await c.ActualizarExcepcion(creada!.Id, Excepcion("Paro extendido"));
        check(Ultima(Esperada("actualizar", "excepcion", creada.Id, "Excepcion de calendario actualizada"), 5), "updating an exception records an actualizar event");
        guardados = repo.Saves;
        await c.ActualizarExcepcion(creada.Id, Excepcion("Paro extendido"));
        check(repo.Auditorias.Count == 5 && repo.Saves == guardados, "updating an exception with the stored values writes nothing and records no event");
        await c.EliminarExcepcion(creada.Id);
        check(Ultima(Esperada("eliminar", "excepcion", creada.Id, "Excepcion de calendario eliminada"), 6), "deleting an exception records an eliminar event");
        await c.EliminarExcepcion(creada.Id);
        check(repo.Auditorias.Count == 6, "deleting a missing exception (404) records no event");

        // Salidas.
        var ruta = CatalogoActivo.Filtrar(datos).Rutas.First();
        SalidaEscrituraDto Salida(int minuto, string? nota = null) => new()
        {
            RutaId = ruta.Id, Dias = DiasOperacion.Sabados, Nota = nota,
            Horas = [new() { Orden = 1, Hora = new TimeOnly(8, minuto) }, new() { Orden = 2, Hora = new TimeOnly(9, minuto) }]
        };
        var salida = ((await c.CrearSalida(Salida(0))).Result as CreatedAtActionResult)?.Value as SalidaAdministracionDto;
        check(salida is not null && Ultima(Esperada("crear", "salida", salida.Id, "Salida creada"), 7) && salida.Id.Length <= 43, "creating a salida records a crear event targeting its id");
        await c.CrearSalida(Salida(0, new string('x', 300)));
        check(repo.Auditorias.Count == 7, "a rejected salida creation (400) records no event");
        await c.ActualizarSalida(salida!.Id, Salida(15));
        check(Ultima(Esperada("actualizar", "salida", salida.Id, "Salida actualizada"), 8), "updating a salida records an actualizar event");
        guardados = repo.Saves;
        var sinCambios = await c.ActualizarSalida(salida.Id, Salida(15));
        check(sinCambios.Result is OkObjectResult && repo.Auditorias.Count == 8 && repo.Saves == guardados, "updating a salida with the stored values writes nothing and records no event");
        await c.ActualizarSalida(salida.Id, Salida(15, "Nota nueva"));
        check(Ultima(Esperada("actualizar", "salida", salida.Id, "Salida actualizada"), 9), "changing only the nota of a salida still records an event");
        var baja = await c.EliminarSalida(salida.Id);
        check(baja is NoContentResult && !datos.Salidas.Single(s => s.Id == salida.Id).Activo && Ultima(Esperada("eliminar", "salida", salida.Id, "Salida eliminada"), 10),
            "deleting a salida deactivates it and records an eliminar event");
        guardados = repo.Saves;
        check(await c.EliminarSalida(salida.Id) is NotFoundResult && repo.Auditorias.Count == 10 && repo.Saves == guardados,
            "deleting an already inactive salida returns 404 without a write or an event");
    }

    // A nonexistent actor answers 401 and writes neither data nor audit.
    private static async Task ActorInexistente(string json, Action<bool, string> check, TimeProvider reloj)
    {
        var datos = Catalog.Data(Catalog.Build(json));
        var repo = new MemoryAdministracionRepository(datos);
        var existente = new Feriado { Fecha = Dia.ToDateTime(TimeOnly.MinValue), Nombre = "Existente" };
        datos.Feriados.Add(existente);
        var propia = new ExcepcionCalendario { Desde = existente.Fecha, Hasta = existente.Fecha, Tipo = TipoExcepcion.SinServicio, Motivo = "Existente" };
        datos.Excepciones.Add(propia);
        var ruta = CatalogoActivo.Filtrar(datos).Rutas.First();
        var salida = new SalidaCatalogo { RutaId = ruta.Id, Dias = DiasOperacion.Sabados };
        datos.Salidas.Add(salida);
        datos.Horas.AddRange([new() { SalidaId = salida.Id, Orden = 1, Hora = new TimeSpan(8, 0, 0) }, new() { SalidaId = salida.Id, Orden = 2, Hora = new TimeSpan(9, 0, 0) }]);
        var c = AuditControllers.Create(new CatalogoAdministracionService(new MemoryCatalogoRepository(datos), repo), reloj, Actor);
        repo.ActorInexistente = true;
        string Instantanea() => string.Join("|", datos.Feriados.Count, datos.Excepciones.Count, datos.Salidas.Count, datos.Horas.Count, existente.Nombre, propia.Motivo, salida.Activo, repo.Auditorias.Count);
        var antes = Instantanea();
        var otraFecha = new DateOnly(2026, 12, 8);
        var acciones = new (string Nombre, Func<Task<IActionResult?>> Ejecutar)[]
        {
            ("POST feriados", async () => (await c.CrearFeriado(new() { Fecha = otraFecha, Nombre = "Nuevo" })).Result),
            ("PUT feriados", async () => (await c.ActualizarFeriado(Dia, new() { Nombre = "Cambiado" })).Result),
            ("DELETE feriados", () => c.EliminarFeriado(Dia)!),
            ("POST excepciones", async () => (await c.CrearExcepcion(new() { Desde = Dia, Hasta = Dia, Tipo = TipoExcepcion.SinServicio, Motivo = "Nueva" })).Result),
            ("PUT excepciones", async () => (await c.ActualizarExcepcion(propia.Id, new() { Desde = Dia, Hasta = Dia, Tipo = TipoExcepcion.SinServicio, Motivo = "Cambiada" })).Result),
            ("DELETE excepciones", () => c.EliminarExcepcion(propia.Id)!),
            ("POST salidas", async () => (await c.CrearSalida(SalidaValida(ruta.Id, 0))).Result),
            ("PUT salidas", async () => (await c.ActualizarSalida(salida.Id, SalidaValida(ruta.Id, 30))).Result),
            ("DELETE salidas", () => c.EliminarSalida(salida.Id)!)
        };
        foreach (var (nombre, ejecutar) in acciones)
            check(await ejecutar() is UnauthorizedResult && Instantanea() == antes, $"MVP-007-10 {nombre} with a nonexistent actor returns 401 and writes no data or audit");
    }

    private static SalidaEscrituraDto SalidaValida(string rutaId, int minuto) => new()
    {
        RutaId = rutaId, Dias = DiasOperacion.Sabados,
        Horas = [new() { Orden = 1, Hora = new TimeOnly(8, minuto) }, new() { Orden = 2, Hora = new TimeOnly(9, minuto) }]
    };

    private static (string Nombre, Func<CatalogoAdministracionController, Task<IActionResult?>> Ejecutar)[] Acciones() =>
    [
        ("POST feriados", async c => (await c.CrearFeriado(new() { Fecha = Dia, Nombre = "X" })).Result),
        ("PUT feriados", async c => (await c.ActualizarFeriado(Dia, new() { Nombre = "X" })).Result),
        ("DELETE feriados", async c => await c.EliminarFeriado(Dia)),
        ("POST excepciones", async c => (await c.CrearExcepcion(new() { Desde = Dia, Hasta = Dia, Motivo = "X" })).Result),
        ("PUT excepciones", async c => (await c.ActualizarExcepcion("id", new() { Desde = Dia, Hasta = Dia, Motivo = "X" })).Result),
        ("DELETE excepciones", async c => await c.EliminarExcepcion("id")),
        ("POST salidas", async c => (await c.CrearSalida(new())).Result),
        ("PUT salidas", async c => (await c.ActualizarSalida("SA-1", new())).Result),
        ("DELETE salidas", async c => await c.EliminarSalida("SA-1"))
    ];
}

internal static class AuditControllers
{
    // actor null = a token without the NameIdentifier claim.
    public static CatalogoAdministracionController Create(ICatalogoAdministracionService service, TimeProvider reloj, string? actor = "admin-publico")
    {
        var claims = actor is null ? [] : new[] { new Claim(ClaimTypes.NameIdentifier, actor) };
        return new CatalogoAdministracionController(service, reloj)
        {
            ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext { User = new ClaimsPrincipal(new ClaimsIdentity(claims, "test", ClaimTypes.Name, ClaimTypes.Role)) } }
        };
    }
}

internal sealed class RelojFijo(DateTimeOffset ahora) : TimeProvider
{
    public override DateTimeOffset GetUtcNow() => ahora;
}

// Service double that counts calls and returns default results; it proves the controller short-circuits and what it forwards.
public class ProxyContador : DispatchProxy
{
    public int Llamadas { get; private set; }
    public object?[]? UltimosArgumentos { get; private set; }

    protected override object? Invoke(MethodInfo? metodo, object?[]? args)
    {
        Llamadas++;
        UltimosArgumentos = args;
        var retorno = metodo!.ReturnType;
        if (retorno == typeof(Task)) return Task.CompletedTask;
        var resultado = retorno.GetGenericArguments()[0];
        return typeof(Task).GetMethod(nameof(Task.FromResult))!.MakeGenericMethod(resultado).Invoke(null, [resultado.IsValueType ? Activator.CreateInstance(resultado) : null]);
    }
}
