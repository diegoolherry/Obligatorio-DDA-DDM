using API_Berruti.DTOs.Catalogo;
using API_Berruti.Models.Catalogo;
using API_Berruti.Models.Operational;
using API_Berruti.Services.Catalogo;
using Microsoft.AspNetCore.Mvc;

// FIN-049: el vehículo de la ruta se conserva al editarla o darla de baja, se asigna desde la administración y sirve para generar.
internal static class RouteVehicleChecks
{
    public static async Task RunAsync(string json, Action<bool, string> check)
    {
        var datos = Catalog.Data(Catalog.Build(json));
        var repo = new MemoryAdministracionRepository(datos);
        var controller = AuditControllers.Create(new CatalogoAdministracionService(new MemoryCatalogoRepository(datos), repo), TimeProvider.System);

        var ruta = datos.Rutas.First(r => r.VehiculoId != null);
        var vehiculo = ruta.VehiculoId;
        RutaEscrituraDto Edicion(string nombre) => new()
        {
            BloqueId = ruta.BloqueId, Clave = ruta.Clave, Familia = ruta.Familia, Nombre = nombre,
            ParadaIds = datos.ParadasRuta.Where(p => p.RutaId == ruta.Id).OrderBy(p => p.Orden).Select(p => p.ParadaId).ToList()
        };
        var editada = await controller.ActualizarRuta(ruta.Id, Edicion("Renombrada"));
        check(editada.Result is OkObjectResult && datos.Rutas.Single(r => r.Id == ruta.Id).VehiculoId == vehiculo,
            "FIN-049 editing a route without mentioning a vehicle keeps it");
        check(await controller.EliminarRuta(ruta.Id) is NoContentResult && datos.Rutas.Single(r => r.Id == ruta.Id) is { Activo: false } baja && baja.VehiculoId == vehiculo,
            "FIN-049 deactivating a route keeps its vehicle");

        // Una solicitud con un vehículo desconocido no cambia nada; el id se compara exacto, como lo usa la generación.
        var (datos2, repo2, admin) = (datos, repo, controller);
        var activa = datos2.Rutas.First(r => r.Activo && r.VehiculoId != null);
        var conocido = activa.VehiculoId!;
        var otro = Vehiculo.Academicos.First(v => v.Id != conocido).Id;
        RutaEscrituraDto Dto(string? vehiculoId, string? clave = null, List<string>? paradas = null) => new()
        {
            BloqueId = activa.BloqueId, Clave = clave ?? activa.Clave, Familia = activa.Familia, Nombre = "Cambiada",
            ParadaIds = paradas ?? datos2.ParadasRuta.Where(p => p.RutaId == activa.Id).OrderBy(p => p.Orden).Select(p => p.ParadaId).ToList(),
            VehiculoId = vehiculoId
        };
        async Task<RutaAdministracionDto> Listada(string id) =>
            ((CatalogoAdministracionDto)((OkObjectResult)(await admin.Obtener()).Result!).Value!).Bloques.SelectMany(b => b.Rutas).Single(r => r.Id == id);
        foreach (var invalido in new[] { "VE-99", conocido.ToLowerInvariant() })
        {
            var guardados = repo2.Saves;
            var cantidad = datos2.Rutas.Count;
            var alta = await admin.CrearRuta(Dto(invalido, "F49-X"));
            var edicion = await admin.ActualizarRuta(activa.Id, Dto(invalido));
            check(new[] { alta.Result, edicion.Result }.All(r => r is BadRequestObjectResult { Value: string m } && m == $"El vehículo {invalido} no existe.")
                && repo2.Saves == guardados && datos2.Rutas.Count == cantidad && datos2.Rutas.Single(r => r.Id == activa.Id).VehiculoId == conocido
                && datos2.Rutas.Single(r => r.Id == activa.Id).Nombre != "Cambiada",
                $"FIN-049 the unknown vehicle {invalido} is rejected with 400 without saving");
        }
        check((await Listada(activa.Id)).VehiculoId == conocido, "FIN-049 the admin listing exposes the route vehicle");
        foreach (var vacio in new[] { null, "", "  " })
            check((await admin.ActualizarRuta(activa.Id, Dto(vacio))).Result is OkObjectResult { Value: RutaAdministracionDto v } && v.VehiculoId == conocido,
                "FIN-049 an absent or blank vehicle keeps the current one");
        check((await admin.ActualizarRuta(activa.Id, Dto(otro))).Result is OkObjectResult { Value: RutaAdministracionDto cambiada } && cambiada.VehiculoId == otro
            && (await Listada(activa.Id)).VehiculoId == otro, "FIN-049 editing assigns another vehicle");

        var sin = (RutaAdministracionDto)((CreatedAtActionResult)(await admin.CrearRuta(Dto(null, "F49-SIN"))).Result!).Value!;
        check(sin.VehiculoId is null, "FIN-049 creating without a vehicle is still accepted");
        var con = (RutaAdministracionDto)((CreatedAtActionResult)(await admin.CrearRuta(Dto(otro, "F49-CON"))).Result!).Value!;
        check(con.VehiculoId == otro, "FIN-049 creating assigns the vehicle");

        await GenerationAsync(json, check);
    }

    // Una ruta creada o reparada desde la administración pasa por la generación; las salidas ya generadas conservan su vehículo.
    private static async Task GenerationAsync(string json, Action<bool, string> check)
    {
        var datos = Catalog.Data(Catalog.Build(json));
        foreach (var salida in datos.Salidas) salida.Activo = false;
        var admin = AuditControllers.Create(new CatalogoAdministracionService(new MemoryCatalogoRepository(datos), new MemoryAdministracionRepository(datos)), TimeProvider.System);
        var paradas = datos.Paradas.Take(2).Select(p => p.Id).ToList();
        var bloqueId = datos.Bloques[0].Id;
        RutaEscrituraDto Dto(string? vehiculoId) => new() { BloqueId = bloqueId, Clave = "F49", Familia = "Prueba", Nombre = "A → B", ParadaIds = paradas, VehiculoId = vehiculoId };
        var ruta = (RutaAdministracionDto)((CreatedAtActionResult)(await admin.CrearRuta(Dto(null))).Result!).Value!;
        async Task CargarSalida(int hora) => await admin.CrearSalida(new()
        {
            RutaId = ruta.Id, Dias = DiasOperacion.LunesAViernes,
            Horas = [new() { Orden = 1, Hora = new TimeOnly(hora, 0) }, new() { Orden = 2, Hora = new TimeOnly(hora, 30) }]
        });
        await CargarSalida(8);
        var generados = new MemoryGeneracionRepository();
        var generacion = new GeneracionServiciosService(new MemoryCatalogoRepository(datos), generados);
        var lunes = new GenerarServiciosDto { Desde = new DateOnly(2026, 11, 9), Hasta = new DateOnly(2026, 11, 9) };
        check((await GenerationAuditTest.Controller(generacion).Generar(lunes)).Result is ConflictObjectResult && generados.Servicios.Count == 0,
            "FIN-049 a route without a vehicle still stops the generation");

        await admin.ActualizarRuta(ruta.Id, Dto("VE-28"));
        var primera = await GenerationAuditTest.EjecutarAsync(generacion, lunes);
        check(primera.ServiciosCreados == 1 && generados.Salidas.Single().VehiculoId == "VE-28" && generados.Asientos.Count == 28,
            "FIN-049 a repaired route generates services with its vehicle");

        // Con una hora nueva, el servicio agregado a una salida ya generada usa los asientos de esa salida.
        await admin.ActualizarRuta(ruta.Id, Dto("VE-46"));
        var salidaId = datos.Salidas.Single(s => s.RutaId == ruta.Id && s.Activo).Id;
        datos.Horas.Single(h => h.SalidaId == salidaId && h.Orden == 1).Hora = new TimeSpan(8, 5, 0);
        await GenerationAuditTest.EjecutarAsync(generacion, lunes);
        check(generados.Salidas.Single().VehiculoId == "VE-28" && generados.Asientos.Count == 28 && generados.Servicios.Count == 2
            && generados.Servicios.All(s => s.Capacidad == 28), "FIN-049 changing the route vehicle does not change an already generated departure");

        // La salida se reasignó a un vehículo distinto del de la ruta: lo que se le agregue toma sus asientos.
        generados.Salidas.Single().VehiculoId = "VE-22";
        generados.Asientos.RemoveAll(a => a.NumeroAsiento > 22);
        foreach (var servicio in generados.Servicios) servicio.Capacidad = 22;
        datos.Horas.Single(h => h.SalidaId == salidaId && h.Orden == 1).Hora = new TimeSpan(8, 10, 0);
        await GenerationAuditTest.EjecutarAsync(generacion, lunes);
        check(generados.Salidas.Single().VehiculoId == "VE-22" && generados.Asientos.Count == 22 && generados.Servicios.Count == 3
            && generados.Servicios.All(s => s.Capacidad == 22), "FIN-049 a service added to a reassigned departure takes that departure's seats");
    }
}
