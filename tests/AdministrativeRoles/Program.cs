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
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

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

var now = new DateTimeOffset(2026, 12, 4, 19, 0, 0, TimeSpan.Zero);
var repo = new RepositorioFalso(new AsignacionRolRegistro("usuario-publico", "u@example.test", "Cobrador", false));
var service = new UsuariosAdministracionService(repo, new RelojFalso(now));
var unchanged = await service.AsignarRolAsync("usuario-publico", "Cobrador", "admin-publico", CancellationToken.None);
Comprobar("el servicio conserva el resultado sin auditoría cuando el repositorio no detecta cambio", !unchanged.CambioRealizado && unchanged.Usuario.Rol == "Cobrador");
Comprobar("el servicio pasa actor público y hora UTC al repositorio", repo.Actor == "admin-publico" && repo.Fecha == now.UtcDateTime && repo.Fecha?.Kind == DateTimeKind.Utc);

var http = new DefaultHttpContext();
var controllerInstance = new UsuariosController(new ServicioFalso())
{
    ControllerContext = new ControllerContext { HttpContext = http }
};
var sinIdentidad = await controllerInstance.AsignarRol("usuario-publico", new AsignarRolDto { Rol = "Pasajero" }, CancellationToken.None);
Comprobar("la acción rechaza un principal sin identidad de usuario", sinIdentidad.Result is UnauthorizedResult);

var context = new BerrutiDbContext(new DbContextOptionsBuilder<BerrutiDbContext>()
    .UseMySQL("server=localhost;database=metadata_only;user=none;password=none")
    .Options);
var entity = context.Model.FindEntityType(typeof(AuditoriaAdministrativa));
var actorForeignKey = entity?.GetForeignKeys().SingleOrDefault(foreignKey => foreignKey.Properties.Any(property => property.Name == "ActorUsuarioId"));
Comprobar("el modelo persiste auditoría en una tabla identificada", entity?.GetTableName() == "auditoria_administrativa" && entity.FindPrimaryKey() is not null);
Comprobar("la auditoría enlaza el actor a usuario con borrado restringido", actorForeignKey?.PrincipalEntityType.ClrType.Name == "Usuario" && actorForeignKey.DeleteBehavior == DeleteBehavior.Restrict);

return fallos == 0 ? 0 : 1;

sealed class RepositorioFalso(AsignacionRolRegistro resultado) : IUsuariosAdministracionRepository
{
    public string? Actor { get; private set; }
    public DateTime? Fecha { get; private set; }

    public Task<IReadOnlyList<(string IdentificadorPublico, string Correo, string? Rol)>> ListarAsync(CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<(string, string, string?)>>([]);

    public Task<AsignacionRolRegistro> AsignarRolAsync(string identificadorPublico, string rol, string actorIdentificadorPublico, DateTime ahoraUtc, CancellationToken cancellationToken)
    {
        Actor = actorIdentificadorPublico;
        Fecha = ahoraUtc;
        return Task.FromResult(resultado);
    }
}

sealed class ServicioFalso : IUsuariosAdministracionService
{
    public Task<IReadOnlyList<UsuarioDirectorioDto>> ListarAsync(CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<UsuarioDirectorioDto>>([]);

    public Task<AsignarRolRespuestaDto> AsignarRolAsync(string identificadorPublico, string rol, string actorIdentificadorPublico, CancellationToken cancellationToken) =>
        Task.FromResult(new AsignarRolRespuestaDto(new UsuarioDirectorioDto(identificadorPublico, "u@example.test", rol), true));
}

sealed class RelojFalso(DateTimeOffset ahora) : TimeProvider
{
    public override DateTimeOffset GetUtcNow() => ahora;
}
