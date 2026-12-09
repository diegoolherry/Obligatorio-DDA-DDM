using System.Security.Claims;
using API_Berruti.Controllers.Operational;
using API_Berruti.DTOs.Operational;
using API_Berruti.Services.Operational;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using System.Reflection;

int checks = 0, failures = 0;
void Check(bool condition, string name)
{
    checks++;
    if (!condition) { failures++; Console.Error.WriteLine($"FAIL {name}"); }
    else Console.WriteLine($"PASS {name}");
}

try
{
    var service = new FakeParadasService();
    Check(typeof(ParadasController).GetCustomAttribute<AuthorizeAttribute>()?.Roles == "Administrador",
        "catalog mutations remain restricted to Administrador");
    var reloj = new RelojFalso(new DateTimeOffset(2026, 12, 4, 19, 30, 0, TimeSpan.Zero));
    var sinIdentidad = new ParadasController(service, reloj)
    {
        ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext() }
    };
    var sinActor = await sinIdentidad.Actualizar("parada-1", new ParadaDto { Nombre = "Ombúes" });
    Check(sinActor.Result is UnauthorizedResult && service.UpdateCalls == 0,
        "mutating endpoint rejects missing actor before invoking the service");

    var controller = new ParadasController(service, reloj)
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
    service.Update = _ => Task.FromException<ParadaDto>(new ArgumentException("Nombre inválido."));
    var invalid = await controller.Actualizar("parada-1", new ParadaDto { Nombre = "" });
    Check(invalid.Result is BadRequestObjectResult { StatusCode: 400 } bad && Equals(bad.Value, "Los datos de la parada no son válidos."),
        "expected validation ArgumentException maps to safe 400");
    Check(service.UpdateCalls == 1, "validation request reaches actual service exactly once");

    service.Update = _ => Task.FromResult(new ParadaDto { Id = "parada-1", Nombre = "Ombúes" });
    var success = await controller.Actualizar("parada-1", new ParadaDto { Nombre = "Ombúes" });
    Check(success.Result is OkObjectResult { StatusCode: 200 }, "valid update preserves 200");
    Check(service.Actor == "admin-publico" && service.FechaUtc == reloj.GetUtcNow().UtcDateTime
        && service.FechaUtc?.Kind == DateTimeKind.Utc, "controller forwards authenticated actor and UTC time");

    var creada = await controller.Crear(new ParadaDto { Nombre = "Nueva parada" });
    Check(creada.Result is CreatedAtActionResult && service.CreateCalls == 1
        && service.Actor == "admin-publico" && service.FechaUtc == reloj.GetUtcNow().UtcDateTime,
        "create preserves 201 and forwards authenticated actor and UTC time");

    service.Update = _ => Task.FromException<ParadaDto>(new KeyNotFoundException());
    var missing = await controller.Actualizar("missing", new ParadaDto { Nombre = "X" });
    Check(missing.Result is NotFoundResult { StatusCode: 404 }, "missing update preserves 404");
}
catch (Exception error)
{
    failures++;
    Console.Error.WriteLine($"FAIL unhandled managed exception: {error.GetType().FullName}: {error.Message}");
}

Console.WriteLine($"{checks - failures}/{checks} PASS");
return failures == 0 ? 0 : 1;

sealed class FakeParadasService : IParadasService
{
    public Func<string, Task<ParadaDto>> Update { get; set; } = _ => throw new InvalidOperationException("Unexpected update");
    public int UpdateCalls { get; private set; }
    public int CreateCalls { get; private set; }
    public string? Actor { get; private set; }
    public DateTime? FechaUtc { get; private set; }
    public Task<IReadOnlyList<ParadaDto>> ListarAsync() => Task.FromResult<IReadOnlyList<ParadaDto>>([]);
    public Task<ParadaDto> CrearAsync(ParadaDto dto, string actorIdentificadorPublico, DateTime fechaUtc)
    {
        CreateCalls++;
        Actor = actorIdentificadorPublico;
        FechaUtc = fechaUtc;
        return Task.FromResult(dto);
    }
    public Task<ParadaDto> ActualizarAsync(string id, ParadaDto dto, string actorIdentificadorPublico, DateTime fechaUtc)
    {
        UpdateCalls++;
        Actor = actorIdentificadorPublico;
        FechaUtc = fechaUtc;
        return Update(id);
    }
    public Task EliminarAsync(string id) => Task.CompletedTask;
}

sealed class RelojFalso(DateTimeOffset ahora) : TimeProvider
{
    public override DateTimeOffset GetUtcNow() => ahora;
}
