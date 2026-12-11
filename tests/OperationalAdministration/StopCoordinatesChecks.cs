using API_Berruti.Controllers.Operational;
using API_Berruti.DTOs.Operational;
using API_Berruti.Models.Operational;
using API_Berruti.Repositories.Operational;
using API_Berruti.Services.Operational;
using Microsoft.AspNetCore.Mvc;

// FIN-021: las paradas guardan latitud y longitud; la API rechaza coordenadas fuera de rango sin guardar cambios.
internal static class StopCoordinatesChecks
{
    public static async Task RunAsync(Action<bool, string> check)
    {
        // Alta válida: persiste y devuelve las coordenadas.
        var repo = new RepositorioParadas();
        var controller = new ParadasController(new ParadasService(repo), TimeProvider.System)
        {
            ControllerContext = new Microsoft.AspNetCore.Mvc.ControllerContext
            {
                HttpContext = new Microsoft.AspNetCore.Http.DefaultHttpContext
                {
                    User = new System.Security.Claims.ClaimsPrincipal(new System.Security.Claims.ClaimsIdentity(
                        [new System.Security.Claims.Claim(System.Security.Claims.ClaimTypes.NameIdentifier, "admin-publico")], "test"))
                }
            }
        };
        var alta = await controller.Crear(new ParadaDto { Nombre = "Carmelo", Latitud = -33.994m, Longitud = -58.278m });
        var creada = (alta.Result as CreatedAtActionResult)?.Value as ParadaDto;
        check(creada is { Latitud: -33.994m, Longitud: -58.278m }, "FIN-021 POST parada devuelve latitud y longitud");
        check(repo.Paradas.Count == 1 && repo.Paradas[0] is { Latitud: -33.994m, Longitud: -58.278m } && repo.Guardados == 1, "FIN-021 POST parada guarda latitud y longitud");

        // Bordes del rango: se aceptan.
        var bordes = await controller.Crear(new ParadaDto { Nombre = "Borde", Latitud = -90m, Longitud = 180m });
        check(bordes.Result is CreatedAtActionResult, "FIN-021 POST parada acepta latitud -90 y longitud 180");
        var bordes2 = await controller.Crear(new ParadaDto { Nombre = "Borde 2", Latitud = 90m, Longitud = -180m });
        check(bordes2.Result is CreatedAtActionResult, "FIN-021 POST parada acepta latitud 90 y longitud -180");

        // Alta inválida: 400 sin agregar ni guardar.
        foreach (var (lat, lng, mensaje, caso) in new (decimal?, decimal?, string, string)[]
        {
            (90.000001m, -58m, "La latitud debe estar entre -90 y 90.", "latitud mayor a 90"),
            (-90.5m, -58m, "La latitud debe estar entre -90 y 90.", "latitud menor a -90"),
            (-33m, 180.1m, "La longitud debe estar entre -180 y 180.", "longitud mayor a 180"),
            (-33m, -181m, "La longitud debe estar entre -180 y 180.", "longitud menor a -180"),
            (null, -58m, "La latitud es obligatoria.", "latitud ausente"),
            (-33m, null, "La longitud es obligatoria.", "longitud ausente"),
            (-33.1234567m, -58m, "La latitud admite hasta 6 decimales.", "latitud con 7 decimales"),
        })
        {
            var antes = (repo.Paradas.Count, repo.Guardados);
            var r = await controller.Crear(new ParadaDto { Nombre = "Inválida", Latitud = lat, Longitud = lng });
            var bad = r.Result as BadRequestObjectResult;
            check(bad is { StatusCode: 400 } && Equals(bad.Value, mensaje), $"FIN-021 POST parada rechaza {caso} con 400 «{mensaje}»");
            check((repo.Paradas.Count, repo.Guardados) == antes, $"FIN-021 POST parada con {caso} no guarda cambios");
        }

        // Edición válida: actualiza nombre y coordenadas.
        var id = creada!.Id!;
        var editada = await controller.Actualizar(id, new ParadaDto { Nombre = "Carmelo centro", Latitud = -33.99m, Longitud = -58.28m });
        check((editada.Result as OkObjectResult)?.Value is ParadaDto { Nombre: "Carmelo centro", Latitud: -33.99m, Longitud: -58.28m },
            "FIN-021 PUT parada devuelve las coordenadas editadas");
        var guardada = repo.Paradas.Single(p => p.Id == id);
        check(guardada is { Latitud: -33.99m, Longitud: -58.28m }, "FIN-021 PUT parada guarda las coordenadas editadas");

        // Edición inválida: 400 y la entidad queda intacta, sin guardar.
        var guardadosAntes = repo.Guardados;
        var invalida = await controller.Actualizar(id, new ParadaDto { Nombre = "Otro nombre", Latitud = -33m, Longitud = -200m });
        check(invalida.Result is BadRequestObjectResult { StatusCode: 400 }, "FIN-021 PUT parada con longitud fuera de rango responde 400");
        check(guardada is { Nombre: "Carmelo centro", Latitud: -33.99m, Longitud: -58.28m } && repo.Guardados == guardadosAntes,
            "FIN-021 PUT parada con longitud fuera de rango no modifica ni guarda");

        // Consulta: el listado incluye las coordenadas.
        var lista = (await controller.Listar()).Result as OkObjectResult;
        check(lista?.Value is IReadOnlyList<ParadaDto> paradas && paradas.Any(p => p is { Id: var pid, Latitud: -33.99m, Longitud: -58.28m } && pid == id),
            "FIN-021 GET paradas incluye latitud y longitud");

        // Comportamiento previo: el nombre sigue siendo obligatorio.
        var sinNombre = await controller.Crear(new ParadaDto { Nombre = " ", Latitud = -33m, Longitud = -58m });
        check(sinNombre.Result is BadRequestObjectResult { Value: "El nombre es obligatorio." }, "FIN-021 POST parada sin nombre sigue respondiendo 400");
    }

    private sealed class RepositorioParadas : IParadasRepository
    {
        public List<Parada> Paradas { get; } = [];
        public int Guardados { get; private set; }
        public Task<List<Parada>> ListarAsync() => Task.FromResult(Paradas.ToList());
        public Task<Parada?> BuscarAsync(string id) => Task.FromResult(Paradas.FirstOrDefault(p => p.Id == id));
        public Task AgregarAsync(Parada parada) { Paradas.Add(parada); return Task.CompletedTask; }
        public Task GuardarAsync() { Guardados++; return Task.CompletedTask; }
        public Task GuardarConAuditoriaAsync(string actor, DateTime fechaUtc, string accion, string objetivo, string detalle) { Guardados++; return Task.CompletedTask; }
        public Task EliminarAsync(Parada parada) { Paradas.Remove(parada); return Task.CompletedTask; }
    }
}
