using System.ComponentModel.DataAnnotations;
using System.Reflection;
using System.Security.Claims;
using API_Berruti.Controllers.Administration;
using API_Berruti.Data;
using API_Berruti.DTOs.Administration;
using API_Berruti.Models.Administration;
using API_Berruti.Repositories.Administration;
using API_Berruti.Services.Administration;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Authorization.Policy;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using MySql.Data.MySqlClient;

var fallos = 0;
void Comprobar(string nombre, bool resultado)
{
    Console.WriteLine($"{(resultado ? "PASS" : "FAIL")}: {nombre}");
    if (!resultado) fallos++;
}

var controller = typeof(UsuariosController);
var authorize = controller.GetCustomAttribute<AuthorizeAttribute>();
Comprobar("la operación de usuarios sigue restringida a Administrador", authorize?.Roles == "Administrador");
var action = controller.GetMethod(nameof(UsuariosController.AsignarRol));
Comprobar("la asignación usa PUT sobre la ruta del usuario", action?.GetCustomAttribute<HttpPutAttribute>()?.Template == "{identificadorPublico}/rol");
var properties = typeof(AsignarRolDto).GetProperties().Select(property => property.Name).ToHashSet(StringComparer.Ordinal);
Comprobar("la solicitud contiene únicamente el rol, nunca actor", properties.SetEquals(["Rol"]));
var solicitudInvalida = new AsignarRolDto { Rol = "SuperAdmin" };
var invalid = new ValidationContext(solicitudInvalida);
Comprobar("el DTO rechaza roles dinámicos", !Validator.TryValidateObject(solicitudInvalida, invalid, [], true));
foreach (var rol in new[] { "Pasajero", "Cobrador", "Administrador", "Vendedor" })
{
    var solicitud = new AsignarRolDto { Rol = rol };
    Comprobar($"el DTO acepta el rol {rol}", Validator.TryValidateObject(solicitud, new ValidationContext(solicitud), [], true));
}

var now = new DateTimeOffset(2026, 12, 4, 19, 0, 0, TimeSpan.Zero);
var repo = new RepositorioFalso(new AsignacionRolRegistro("usuario-publico", "u@example.test", "Cobrador", false));
var service = new UsuariosAdministracionService(repo, new RelojFalso(now));
var unchanged = await service.AsignarRolAsync("usuario-publico", "Cobrador", "admin-publico", CancellationToken.None);
// Solo pasa-plano: la ausencia real de auditoría al repetir el rol se prueba contra MySQL en tests/MySqlAdministration.
Comprobar("el servicio pasa tal cual el resultado del repositorio (pass-through; no prueba auditoría)", !unchanged.CambioRealizado && unchanged.Usuario.Rol == "Cobrador");
Comprobar("el servicio pasa actor público y hora UTC al repositorio", repo.Actor == "admin-publico" && repo.Fecha == now.UtcDateTime && repo.Fecha?.Kind == DateTimeKind.Utc);

var http = new DefaultHttpContext();
var controllerInstance = new UsuariosController(new ServicioFalso())
{
    ControllerContext = new ControllerContext { HttpContext = http }
};
var sinIdentidad = await controllerInstance.AsignarRol("usuario-publico", new AsignarRolDto { Rol = "Pasajero" }, CancellationToken.None);
Comprobar("la acción rechaza un principal sin identidad de usuario", sinIdentidad.Result is UnauthorizedResult);

// 401/403/200 del PUT con el esquema de AdministrativeDirectory, usando los metadatos [Authorize] reales de la acción.
var metadatosPut = new EndpointMetadataCollection([.. action!.GetCustomAttributes(true), .. controller.GetCustomAttributes(true)]);
var servicios = new ServiceCollection();
servicios.AddLogging();
servicios.AddRouting();
servicios.AddAuthorization();
servicios.AddSingleton<IAuthorizationMiddlewareResultHandler, ResultadoAutorizacionDePrueba>();
using var proveedor = servicios.BuildServiceProvider();
var middleware = new AuthorizationMiddleware(_ => Task.CompletedTask,
    proveedor.GetRequiredService<IAuthorizationPolicyProvider>(), proveedor,
    proveedor.GetRequiredService<ILogger<AuthorizationMiddleware>>());
await ComprobarAutorizacionAsync("PUT rol sin identidad recibe 401", null, StatusCodes.Status401Unauthorized);
await ComprobarAutorizacionAsync("PUT rol con rol Pasajero recibe 403", "Pasajero", StatusCodes.Status403Forbidden);
await ComprobarAutorizacionAsync("PUT rol con rol Cobrador recibe 403", "Cobrador", StatusCodes.Status403Forbidden);
await ComprobarAutorizacionAsync("PUT rol con rol Vendedor recibe 403", "Vendedor", StatusCodes.Status403Forbidden);
await ComprobarAutorizacionAsync("PUT rol con rol Administrador llega a la acción", "Administrador", StatusCodes.Status200OK);

async Task ComprobarAutorizacionAsync(string nombre, string? rol, int esperado)
{
    var contexto = new DefaultHttpContext { RequestServices = proveedor };
    contexto.SetEndpoint(new Endpoint(_ => Task.CompletedTask, metadatosPut, "asignar-rol"));
    if (rol is not null)
        contexto.User = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.Role, rol)], "RolesTests", ClaimTypes.Name, ClaimTypes.Role));
    await middleware.Invoke(contexto);
    Comprobar($"{nombre} (HTTP {contexto.Response.StatusCode})", contexto.Response.StatusCode == esperado);
}

// Traducción del controller: excepciones propias → HTTP; la genérica InvalidOperationException ya no se traduce a 409.
async Task<IActionResult?> LlamarAsync(Exception? error)
{
    var principal = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, "admin-publico")], "RolesTests"));
    var instancia = new UsuariosController(new ServicioFalso(error))
    {
        ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext { User = principal } }
    };
    return (await instancia.AsignarRol("usuario-publico", new AsignarRolDto { Rol = "Pasajero" }, CancellationToken.None)).Result;
}
var ultimoAdministrador = await LlamarAsync(new UltimoAdministradorException()) as ConflictObjectResult;
Comprobar("último administrador responde 409 con código y mensaje", ultimoAdministrador?.StatusCode == 409
    && System.Text.Json.JsonSerializer.SerializeToElement(ultimoAdministrador.Value) is var motivo
    && motivo.GetProperty("codigo").GetString() == "ultimoAdministrador"
    && motivo.GetProperty("mensaje").GetString() == "No se puede dejar el sistema sin administradores.");
Comprobar("rol no disponible responde 409", await LlamarAsync(new RolNoDisponibleException()) is ConflictResult);
Comprobar("actor inexistente responde 401 (no 404)", await LlamarAsync(new ActorAdministrativoInexistenteException()) is UnauthorizedResult);
Comprobar("usuario objetivo inexistente responde 404", await LlamarAsync(new KeyNotFoundException()) is NotFoundResult);
var propagada = false;
try { await LlamarAsync(new InvalidOperationException("SingleOrDefault")); } catch (InvalidOperationException) { propagada = true; }
Comprobar("una InvalidOperationException genérica no se traduce a 409", propagada);

var context = new BerrutiDbContext(new DbContextOptionsBuilder<BerrutiDbContext>()
    .UseMySQL("server=localhost;database=metadata_only;user=none;password=none")
    .Options);
var entity = context.Model.FindEntityType(typeof(AuditoriaAdministrativa));
var actorForeignKey = entity?.GetForeignKeys().SingleOrDefault(foreignKey => foreignKey.Properties.Any(property => property.Name == "ActorUsuarioId"));
Comprobar("el modelo persiste auditoría en una tabla identificada", entity?.GetTableName() == "auditoria_administrativa" && entity.FindPrimaryKey() is not null);
Comprobar("la auditoría enlaza el actor a usuario con borrado restringido", actorForeignKey?.PrincipalEntityType.ClrType.Name == "Usuario" && actorForeignKey.DeleteBehavior == DeleteBehavior.Restrict);
Comprobar("la excepción de concurrencia EF se reconoce como conflicto esperado",
    AsignacionRolConcurrenteException.EsConflictoEsperado(new DbUpdateConcurrencyException()));
Comprobar("el índice único de membresía duplicada se reconoce como conflicto esperado",
    AsignacionRolConcurrenteException.EsDuplicadoMembresia(1062, "Duplicate entry for key 'ux_usuario_rol_usuario_id'"));
Comprobar("la clave primaria de usuario_rol se reconoce como conflicto esperado",
    AsignacionRolConcurrenteException.EsDuplicadoMembresia(1062, "Duplicate entry for key 'usuario_rol.PRIMARY'"));
Comprobar("un duplicado de otra restricción no se convierte en conflicto de rol",
    !AsignacionRolConcurrenteException.EsDuplicadoMembresia(1062, "Duplicate entry for key 'uq_rol_nombre'"));
Comprobar("una clave primaria de otra tabla no se convierte en conflicto de rol",
    !AsignacionRolConcurrenteException.EsDuplicadoMembresia(1062, "Duplicate entry for key 'auditoria_administrativa.PRIMARY'"));
Comprobar("un nombre de clave primaria no calificado no se convierte en conflicto de rol",
    !AsignacionRolConcurrenteException.EsDuplicadoMembresia(1062, "Duplicate entry for key 'PRIMARY'"));
Comprobar("otro código MySQL no se convierte en conflicto de rol",
    !AsignacionRolConcurrenteException.EsDuplicadoMembresia(1452, "Cannot add foreign key"));
Comprobar("un error de actualización ajeno no se clasifica como concurrencia",
    !AsignacionRolConcurrenteException.EsConflictoEsperado(new DbUpdateException("unrelated")));

// MySqlException no tiene constructor público: se crea por reflexión (como en tests/AbonoAssignment) con el número real de MySQL.
static MySqlException ErrorMySql(string mensaje, int numero) => (MySqlException)typeof(MySqlException)
    .GetConstructor(BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public, [typeof(string), typeof(int)])!.Invoke([mensaje, numero]);
var bloqueo = ErrorMySql("Lock wait timeout exceeded; try restarting transaction", 1205);
var interbloqueo = ErrorMySql("Deadlock found when trying to get lock; try restarting transaction", 1213);
Comprobar("la MySqlException construida por reflexión conserva su número", bloqueo.Number == 1205 && interbloqueo.Number == 1213);
Comprobar("1205 dentro de DbUpdateException se clasifica como conflicto de concurrencia",
    AsignacionRolConcurrenteException.EsConflictoEsperado(new DbUpdateException("save", bloqueo)));
Comprobar("1213 dentro de DbUpdateException se clasifica como conflicto de concurrencia",
    AsignacionRolConcurrenteException.EsConflictoEsperado(new DbUpdateException("save", interbloqueo)));
Comprobar("1205 lanzado directamente (consulta FOR UPDATE) se clasifica como conflicto de concurrencia",
    AsignacionRolConcurrenteException.EsConflictoEsperado(bloqueo));
Comprobar("1213 lanzado directamente (consulta FOR UPDATE) se clasifica como conflicto de concurrencia",
    AsignacionRolConcurrenteException.EsConflictoEsperado(interbloqueo));
Comprobar("un duplicado 1062 real de la membresía dentro de DbUpdateException se clasifica como conflicto",
    AsignacionRolConcurrenteException.EsConflictoEsperado(new DbUpdateException("save", ErrorMySql("Duplicate entry 'x' for key 'usuario_rol.ux_usuario_rol_usuario_id'", 1062))));
Comprobar("otro error MySQL real dentro de DbUpdateException no se clasifica como concurrencia",
    !AsignacionRolConcurrenteException.EsConflictoEsperado(new DbUpdateException("save", ErrorMySql("Cannot add or update a child row", 1452))));
Comprobar("el conflicto de concurrencia ya no es InvalidOperationException",
    !typeof(InvalidOperationException).IsAssignableFrom(typeof(AsignacionRolConcurrenteException)));

var conflictoController = new UsuariosController(new ServicioFalso(new AsignacionRolConcurrenteException(new Exception("internal db details"))))
{
    ControllerContext = new ControllerContext
    {
        HttpContext = new DefaultHttpContext
        {
            User = new ClaimsPrincipal(new ClaimsIdentity([
                new Claim(ClaimTypes.NameIdentifier, "admin-publico")
            ], "test"))
        }
    }
};
var conflictoHttp = await conflictoController.AsignarRol("usuario-publico",
    new AsignarRolDto { Rol = "Pasajero" }, CancellationToken.None);
var conflicto = conflictoHttp.Result as ConflictObjectResult;
var cuerpo = System.Text.Json.JsonSerializer.Serialize(conflicto?.Value);
Comprobar("un conflicto de concurrencia se traduce a 409 con mensaje seguro",
    conflicto?.StatusCode == StatusCodes.Status409Conflict && cuerpo.Contains("Recarg", StringComparison.Ordinal));
Comprobar("el 409 de concurrencia no expone detalle de base de datos",
    !cuerpo.Contains("internal db details", StringComparison.Ordinal) && !cuerpo.Contains("MySql", StringComparison.OrdinalIgnoreCase));

return fallos == 0 ? 0 : 1;

sealed class RepositorioFalso(AsignacionRolRegistro resultado) : IUsuariosAdministracionRepository
{
    public string? Actor { get; private set; }
    public DateTime? Fecha { get; private set; }

    public Task<IReadOnlyList<(string IdentificadorPublico, string Correo, string? Rol, string? AgenciaId)>> ListarAsync(CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<(string, string, string?, string?)>>([]);

    public Task<AsignacionRolRegistro> AsignarRolAsync(string identificadorPublico, string rol, string actorIdentificadorPublico, DateTime ahoraUtc, CancellationToken cancellationToken)
    {
        Actor = actorIdentificadorPublico;
        Fecha = ahoraUtc;
        return Task.FromResult(resultado);
    }
}

sealed class ResultadoAutorizacionDePrueba : IAuthorizationMiddlewareResultHandler
{
    public Task HandleAsync(RequestDelegate next, HttpContext context, AuthorizationPolicy policy, PolicyAuthorizationResult result)
    {
        if (result.Challenged) { context.Response.StatusCode = StatusCodes.Status401Unauthorized; return Task.CompletedTask; }
        if (result.Forbidden) { context.Response.StatusCode = StatusCodes.Status403Forbidden; return Task.CompletedTask; }
        context.Response.StatusCode = StatusCodes.Status200OK;
        return next(context);
    }
}

sealed class ServicioFalso(Exception? error = null) : IUsuariosAdministracionService
{
    public Task<IReadOnlyList<UsuarioDirectorioDto>> ListarAsync(CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<UsuarioDirectorioDto>>([]);

    public Task<AsignarRolRespuestaDto> AsignarRolAsync(string identificadorPublico, string rol, string actorIdentificadorPublico, CancellationToken cancellationToken) =>
        error is not null ? Task.FromException<AsignarRolRespuestaDto>(error) : Task.FromResult(new AsignarRolRespuestaDto(new UsuarioDirectorioDto(identificadorPublico, "u@example.test", rol, null), true));
}

sealed class RelojFalso(DateTimeOffset ahora) : TimeProvider
{
    public override DateTimeOffset GetUtcNow() => ahora;
}
