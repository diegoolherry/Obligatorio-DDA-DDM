using System.Reflection;
using System.Security.Claims;
using API_Berruti.Controllers.Administration;
using API_Berruti.DTOs.Administration;
using API_Berruti.Repositories.Administration;
using API_Berruti.Services.Administration;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Authorization.Policy;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

var fallos = 0;
void Comprobar(string nombre, bool resultado)
{
    Console.WriteLine($"{(resultado ? "PASS" : "FAIL")}: {nombre}");
    if (!resultado) fallos++;
}

var autorizacion = typeof(UsuariosController).GetCustomAttribute<AuthorizeAttribute>();
Comprobar("el controller declara Administrador", autorizacion?.Roles == "Administrador");
var propiedades = typeof(UsuarioDirectorioDto).GetProperties().Select(p => p.Name).ToHashSet(StringComparer.Ordinal);
Comprobar("el DTO expone identidad pública, correo, rol y agencia opcionales", propiedades.SetEquals(["IdentificadorPublico", "Correo", "Rol", "AgenciaId"]));
Comprobar("el DTO no expone identificadores internos ni credenciales", !propiedades.Overlaps(["Identificador", "Contrasena", "PasswordHash", "UsuarioId"]));
var lista = await new UsuariosAdministracionService(new RepositorioFalso(), TimeProvider.System).ListarAsync(CancellationToken.None);
Comprobar("el servicio conserva usuarios sin rol y mapea solo los campos públicos", lista.Count == 2 && lista[0].Rol is null && lista[0].IdentificadorPublico == "publico-1" && lista[1].Rol == "Administrador");

var servicios = new ServiceCollection();
servicios.AddLogging();
servicios.AddRouting();
servicios.AddAuthorization();
servicios.AddSingleton<IAuthorizationMiddlewareResultHandler, ResultadoAutorizacionDePrueba>();
using var proveedor = servicios.BuildServiceProvider();
var middleware = new AuthorizationMiddleware(_ => Task.CompletedTask,
    proveedor.GetRequiredService<IAuthorizationPolicyProvider>(), proveedor,
    proveedor.GetRequiredService<ILogger<AuthorizationMiddleware>>());

await ComprobarAutorizacionAsync("sin identidad recibe 401", proveedor, middleware, null, StatusCodes.Status401Unauthorized);
await ComprobarAutorizacionAsync("rol Pasajero recibe 403", proveedor, middleware, "Pasajero", StatusCodes.Status403Forbidden);
await ComprobarAutorizacionAsync("rol Administrador llega al endpoint", proveedor, middleware, "Administrador", StatusCodes.Status200OK);
return fallos == 0 ? 0 : 1;

async Task ComprobarAutorizacionAsync(string nombre, IServiceProvider provider, AuthorizationMiddleware auth, string? rol, int esperado)
{
    var context = new DefaultHttpContext { RequestServices = provider };
    context.SetEndpoint(new Endpoint(_ => Task.CompletedTask,
        new EndpointMetadataCollection(new AuthorizeAttribute { Roles = "Administrador" }), "directorio"));
    if (rol is not null)
    {
        var identidad = new ClaimsIdentity([new Claim(ClaimTypes.Role, rol)], "DirectorioTests", ClaimTypes.Name, ClaimTypes.Role);
        context.User = new ClaimsPrincipal(identidad);
    }
    if (rol == "Pasajero")
    {
        Comprobar("principal autenticado no tiene Administrador", context.User.Identity?.IsAuthenticated == true && !context.User.IsInRole("Administrador"));
        Comprobar("endpoint conserva los metadatos de rol", context.GetEndpoint()?.Metadata.GetMetadata<IAuthorizeData>()?.Roles == "Administrador");
    }
    await auth.Invoke(context);
    Comprobar($"{nombre} (HTTP {context.Response.StatusCode})", context.Response.StatusCode == esperado);
}

sealed class RepositorioFalso : IUsuariosAdministracionRepository
{
    public Task<IReadOnlyList<(string IdentificadorPublico, string Correo, string? Rol, string? AgenciaId)>> ListarAsync(CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<(string, string, string?, string?)>>([("publico-1", "sin-rol@example.test", null, null), ("publico-2", "admin@example.test", "Administrador", null)]);

    public Task<AsignacionRolRegistro> AsignarRolAsync(string identificadorPublico, string rol, string actorIdentificadorPublico, DateTime ahoraUtc, CancellationToken cancellationToken) =>
        throw new NotSupportedException();
}

sealed class ResultadoAutorizacionDePrueba : IAuthorizationMiddlewareResultHandler
{
    public Task HandleAsync(RequestDelegate next, HttpContext context, AuthorizationPolicy policy, PolicyAuthorizationResult result)
    {
        if (result.Challenged)
        {
            context.Response.StatusCode = StatusCodes.Status401Unauthorized;
            return Task.CompletedTask;
        }
        if (result.Forbidden)
        {
            context.Response.StatusCode = StatusCodes.Status403Forbidden;
            return Task.CompletedTask;
        }
        context.Response.StatusCode = StatusCodes.Status200OK;
        return next(context);
    }
}
