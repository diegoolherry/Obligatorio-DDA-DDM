using System.Reflection;
using API_Berruti.Controllers.Administration;
using API_Berruti.DTOs.Administration;
using API_Berruti.Repositories.Administration;
using API_Berruti.Services.Administration;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

var fallos = 0;
void Verificar(string nombre, bool resultado)
{
    Console.WriteLine($"{(resultado ? "PASS" : "FAIL")}: {nombre}");
    if (!resultado) fallos++;
}

var controller = typeof(AuditoriaAdministrativaController);
Verificar("la consulta está restringida al rol Administrador",
    controller.GetCustomAttribute<AuthorizeAttribute>()?.Roles == "Administrador");
Verificar("la ruta es de solo lectura y usa GET",
    controller.GetCustomAttribute<RouteAttribute>()?.Template == "api/administracion/auditoria"
    && controller.GetMethod(nameof(AuditoriaAdministrativaController.Listar))?.GetCustomAttribute<HttpGetAttribute>() is not null);

var campos = typeof(AuditoriaConsultaDto).GetProperties().Select(p => p.Name).ToHashSet(StringComparer.Ordinal);
Verificar("el DTO contiene solo campos públicos y detalle seguro",
    campos.SetEquals(["ActorIdentificadorPublico", "FechaUtc", "Accion", "Recurso", "IdentificadorPublicoObjetivo", "DetalleSeguro"]));
Verificar("el DTO no expone IDs internos ni credenciales",
    !campos.Overlaps(["Id", "ActorUsuarioId", "Contrasena", "Token", "QrOpaco", "RespuestaJson"]));

var registrada = new DateTime(2026, 12, 4, 12, 30, 0, DateTimeKind.Unspecified);
var repositorio = new RepositorioFalso([
    new("actor-publico", registrada, "suspender_abonos", "asignacion_abonos", "objetivo-publico", "estado=suspendido")
]);
var resultado = await new AuditoriaAdministrativaService(repositorio).ListarAsync(CancellationToken.None);
Verificar("el servicio preserva actor, acción, recurso, objetivo y detalle guardados",
    resultado.Count == 1 && resultado[0].ActorIdentificadorPublico == "actor-publico"
    && resultado[0].Accion == "suspender_abonos" && resultado[0].Recurso == "asignacion_abonos"
    && resultado[0].IdentificadorPublicoObjetivo == "objetivo-publico" && resultado[0].DetalleSeguro == "estado=suspendido");
Verificar("la fecha registrada se proyecta explícitamente como UTC",
    resultado.Count == 1 && resultado[0].FechaUtc == registrada && resultado[0].FechaUtc.Kind == DateTimeKind.Utc);

var vacio = await new AuditoriaAdministrativaService(new RepositorioFalso([])).ListarAsync(CancellationToken.None);
Verificar("una auditoría sin eventos devuelve una lista vacía", vacio.Count == 0);
return fallos == 0 ? 0 : 1;

sealed class RepositorioFalso(IReadOnlyList<AuditoriaAdministrativaRegistro> registros) : IAuditoriaAdministrativaRepository
{
    public Task<IReadOnlyList<AuditoriaAdministrativaRegistro>> ListarAsync(CancellationToken cancellationToken) =>
        Task.FromResult(registros);
}
