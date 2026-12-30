using System.Reflection;
using System.Security.Claims;
using API_Berruti.Controllers.Catalogo;
using API_Berruti.Data.Catalogo;
using API_Berruti.DTOs.Catalogo;
using API_Berruti.Models.Catalogo;
using API_Berruti.Models.Operational;
using API_Berruti.Repositories.Catalogo;
using API_Berruti.Services.Catalogo;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Http;

// Executable checks for FIN-001 (route catalog, calendars and service generation) and FIN-008 (catalog administration).
// Run from the repository root: dotnet run --project tests/RouteCatalog/RouteCatalog.csproj --no-launch-profile
var failures = new List<string>();
var checkCount = 0;
void Check(bool ok, string name) { checkCount++; if (!ok) failures.Add(name); }

try
{
    var json = File.ReadAllText(Path.Combine(Directory.GetCurrentDirectory(), "src/Api/API-Berruti/API-Berruti/Data/Catalogo/horarios-invierno-2026.json"));
    TranscriptionChecks.Run(json, Check);
    await CalendarChecks.RunAsync(json, Check);
    await GenerationChecks.RunAsync(json, Check);
    await AdversarialChecks.RunAsync(json, Check);
    await DepartureGenerationChecks.RunAsync(json, Check);
    await SharedDepartureChecks.RunAsync(json, Check);
    await EstimationChecks.RunAsync(json, Check);
    await ResetChecks.RunAsync(json, Check);
    await InactiveCatalogChecks.RunAsync(json, Check);
    await CatalogAdministrationChecks.RunAsync(json, Check);
    await RouteVehicleChecks.RunAsync(json, Check);
    SeedStopCoordinatesChecks.Run(json, Check);
    await CalendarAdministrationChecks.RunAsync(json, Check);
    await CatalogAuditChecks.RunAsync(json, Check);
    await Demo2027Checks.RunAsync(json, Check);
}
catch (Exception e)
{
    failures.Add($"unexpected exception: {e}");
}

foreach (var failure in failures) Console.Error.WriteLine($"FAIL: {failure}");
Console.WriteLine($"{checkCount - failures.Count(f => !f.StartsWith("unexpected"))}/{checkCount} checks passed.");
return failures.Count == 0 ? 0 : 1;

internal static class Catalog
{
    public static CatalogoSembrado Build(string json) => HorariosPublicados.Construir(HorariosPublicados.Leer(json), []);

    public static DatosCatalogo Data(CatalogoSembrado c) =>
        new(c.Bloques, c.Rutas, c.ParadasRuta, c.Salidas, c.Horas, c.ParadasNuevas, c.Feriados, c.Excepciones);
}

internal sealed class MemoryCatalogoRepository(DatosCatalogo datos) : ICatalogoRepository
{
    public Task<DatosCatalogo> ObtenerAsync() => Task.FromResult(datos);
}

internal sealed class MemoryGeneracionRepository : IGeneracionServiciosRepository
{
    public List<Tramo> Tramos { get; } = [];
    public List<Servicio> Servicios { get; } = [];
    public List<Tarifa> Tarifas { get; } = [];
    public List<Salida> Salidas { get; } = [];
    public List<ParadaSalida> Paradas { get; } = [];
    public List<AsientoSalida> Asientos { get; } = [];
    // Contador "SA-": valor actual y cuántas actualizaciones recibió (una por lote, no una por salida).
    public int UltimoSalida { get; set; }
    public int ActualizacionesContador { get; private set; }
    public int Saves { get; private set; }
    public bool FailWithConflict { get; set; }
    // Emula al repositorio real cuando el actor del token ya no existe: lanza antes de guardar nada.
    public bool ActorInexistente { get; set; }
    public List<GenerationAuditRecord> Auditorias { get; } = [];

    public Task<List<Tramo>> ListarTramosAsync() => Task.FromResult(Tramos.ToList());
    public Task<List<Vehiculo>> ListarVehiculosAsync() => Task.FromResult(Vehiculo.Academicos.ToList());
    public Task<List<Tarifa>> ListarTarifasAsync() => Task.FromResult(Tarifas.ToList());
    public Task<List<Salida>> ListarSalidasGeneradasAsync(DateOnly desde, DateOnly hasta) =>
        Task.FromResult(Salidas.Where(s => s.SalidaCatalogoId != null && s.Fecha >= desde && s.Fecha <= hasta).ToList());
    public Task<List<Servicio>> ListarGeneradosAsync(DateTime desde, DateTime hasta) =>
        Task.FromResult(Servicios.Where(s => s.SalidaCatalogoId != null && s.Salida >= desde && s.Salida < hasta).ToList());
    public Task GuardarAsync(IReadOnlyList<Tramo> tramosNuevos, IReadOnlyList<Tarifa> tarifasNuevas, IReadOnlyList<PlanSalida> salidasNuevas, IReadOnlyList<Servicio> serviciosEnSalidasExistentes,
        string? actor, DateTime fechaUtc)
    {
        if (FailWithConflict) throw new GeneracionConcurrenteException(new InvalidOperationException("duplicate"));
        if (ActorInexistente && actor is not null) throw new API_Berruti.Repositories.Administration.ActorAdministrativoInexistenteException();
        var ids = IdsSalida.Reservar(UltimoSalida, salidasNuevas.Count);
        Saves++;
        if (salidasNuevas.Count > 0) { UltimoSalida += salidasNuevas.Count; ActualizacionesContador++; }
        Tramos.AddRange(tramosNuevos);
        Tarifas.AddRange(tarifasNuevas);
        for (var i = 0; i < salidasNuevas.Count; i++)
        {
            salidasNuevas[i].AsignarId(ids[i]);
            Salidas.Add(salidasNuevas[i].Salida);
            Paradas.AddRange(salidasNuevas[i].Paradas);
            Asientos.AddRange(salidasNuevas[i].Asientos);
            Servicios.AddRange(salidasNuevas[i].Servicios);
        }
        Servicios.AddRange(serviciosEnSalidasExistentes);
        var serviciosAuditados = salidasNuevas.SelectMany(plan => plan.Servicios).Concat(serviciosEnSalidasExistentes).ToList();
        if (actor is null) return Task.CompletedTask; // reinicio local: sin auditoría
        Auditorias.AddRange(tramosNuevos.Select(tramo => new GenerationAuditRecord(actor, fechaUtc, "crear", "tramo", tramo.Id, "Tramo generado")));
        Auditorias.AddRange(serviciosAuditados.Select(servicio => new GenerationAuditRecord(actor, fechaUtc, "crear", "servicio", servicio.Id, "Servicio generado")));
        return Task.CompletedTask;
    }
}

internal sealed record GenerationAuditRecord(string Actor, DateTime FechaUtc, string Accion, string Recurso, string Objetivo, string Detalle);

internal static class GenerationAuditTest
{
    public const string Actor = "admin-generacion";
    public static readonly DateTime FechaUtc = new(2031, 5, 12, 10, 30, 0, DateTimeKind.Utc);

    public static Task<ResultadoGeneracionDto> EjecutarAsync(IGeneracionServiciosService service, GenerarServiciosDto dto) =>
        service.GenerarAsync(dto, Actor, FechaUtc);

    public static GeneracionServiciosController Controller(IGeneracionServiciosService service, bool incluirActor = true)
    {
        var controller = new GeneracionServiciosController(service, new FixedTimeProvider(new DateTimeOffset(FechaUtc)));
        var claims = new List<Claim> { new(ClaimTypes.Role, "Administrador") };
        if (incluirActor) claims.Add(new Claim(ClaimTypes.NameIdentifier, Actor));
        controller.ControllerContext = new ControllerContext
        {
            HttpContext = new DefaultHttpContext { User = new ClaimsPrincipal(new ClaimsIdentity(claims, "test")) }
        };
        return controller;
    }
}

internal sealed class FixedTimeProvider(DateTimeOffset now) : TimeProvider
{
    public override DateTimeOffset GetUtcNow() => now;
}

internal static class TranscriptionChecks
{
    public static void Run(string json, Action<bool, string> check)
    {
        var archivo = HorariosPublicados.Leer(json);
        check(HorariosPublicados.Validar(archivo).Count == 0, "versioned transcription is consistent");
        check(archivo.Fuente?.Url == "http://www.berruttiturismo.com.uy/horarios.html", "transcription documents the published source URL");
        check(new[] { "\"tarifa", "\"capacidad", "\"importe", "\"vehiculo", "\"flota" }.All(clave => !json.Contains(clave, StringComparison.OrdinalIgnoreCase)),
            "transcription has no fare, capacity or fleet fields");

        var rutas = archivo.Bloques!.SelectMany(b => b.Rutas!).ToList();
        var familias = rutas.Select(r => r.Familia).ToHashSet();
        check(familias.SetEquals(["Nueva Palmira–Colonia", "Conexiones de Ombúes y Conchillas", "Carmelo–Mercedes", "Nueva Palmira–Carmelo", "Nueva Palmira–Agraciada"]),
            "the five approved families are present");
        foreach (var familia in familias.Where(f => f != "Conexiones de Ombúes y Conchillas"))
            check(rutas.Where(r => r.Familia == familia).Select(r => r.Paradas!.First()).Distinct().Count() == 2, $"{familia} has both directions");

        var polancos = rutas.Where(r => r.Clave.EndsWith("-P")).ToList();
        check(polancos.Select(r => r.Clave).ToHashSet().SetEquals(["NP-COL-P", "COL-NP-P", "NP-CAR-P", "CAR-NP-P"]), "Polancos variants exist in both directions");
        check(polancos.All(r => r.Paradas!.Contains("Polancos") && r.Salidas!.All(s => s.Codigos!.Split('-').Contains("P"))), "Polancos variants carry the stop and the P code");
        check(polancos.All(r => r.Salidas!.All(s => s.Horas![r.Paradas!.IndexOf("Polancos")] is null)), "Polancos has no invented time");
        check(rutas.Where(r => !r.Clave.EndsWith("-P")).All(r => r.Salidas!.All(s => s.Codigos is null || !s.Codigos.Split('-').Contains("P"))),
            "trips marked P only live in Polancos variants");

        int Count(string ruta, string dias) => rutas.Single(r => r.Clave == ruta).Salidas!.Count(s => s.Dias == dias);
        check(Count("NP-COL", "LunesAViernes") == 9 && Count("NP-COL-P", "LunesAViernes") == 1 && Count("COL-NP", "LunesAViernes") == 9 && Count("COL-NP-P", "LunesAViernes") == 1,
            "Palmira–Colonia weekday block has 10 trips per direction");
        check(Count("NP-COL", "Sabados") == 4 && Count("COL-NP", "Sabados") == 4 && Count("NP-COL", "DomingosYFeriados") == 3 && Count("COL-NP", "DomingosYFeriados") == 4,
            "Palmira–Colonia weekend counts match the source");
        check(Count("CAR-MER", "LunesAViernes") == 1 && Count("CAR-MER", "LunesASabado") == 1 && Count("MER-CAR", "LunesASabado") == 1,
            "Carmelo–Mercedes keeps weekday and Monday–Saturday trips");
        check(rutas.Single(r => r.Clave == "NP-AGR").Salidas!.Single().Dias == "LunesYViernes", "Agraciada runs Mondays and Fridays only");
        var primera = rutas.Single(r => r.Clave == "NP-COL").Salidas!.First();
        check(primera.Horas!.SequenceEqual(["05:20", "05:50", "06:15", "07:05"]), "first Palmira–Colonia weekday trip matches the source");
        var nota = rutas.Single(r => r.Clave == "COL-NP").Salidas!.Single(s => s.Horas![0] == "20:15" && s.Dias == "LunesAViernes");
        check(nota.Nota == "Finaliza en Paraguay y Jacinto Laguna", "trip footnote (2) is preserved");

        var bloques = archivo.Bloques!.ToDictionary(b => b.Clave);
        check(bloques["NP-COL"].VigenteDesde == "2026-03-02" && bloques["NP-COL"].VigenteHasta == "2026-12-31", "main block validity is 02/03/26–31/12/26 (extended by the team)");
        check(bloques["NP-COL"].NotaVigencia?.Contains("no verificada") == true && bloques["CAR-MER"].NotaVigencia is null, "only the main block extension is flagged as unverified");
        check(bloques["CAR-MER"].VigenteDesde == "2026-03-02" && bloques["CAR-MER"].VigenteHasta is null, "Carmelo–Mercedes does not inherit the end date");
        check(bloques["NP-CAR"].VigenteHasta is null && bloques["NP-AGR"].VigenteHasta is null, "other blocks do not inherit the main validity");

        // The validator rejects inconsistent transcriptions with a precise reason.
        var invalido = json.Replace("[\"05:20\", \"05:50\", \"06:15\", \"07:05\"]", "[\"05:20\", \"05:10\", \"06:15\", \"07:05\"]");
        check(Rejects(invalido, "NP-COL salida 1: las horas deben crecer"), "decreasing times are rejected");
        check(Rejects(json.Replace("[\"05:20\", \"05:50\", \"06:15\", \"07:05\"]", "[\"05:20\", \"05:50\", \"06:15\"]"), "NP-COL salida 1: tiene 3 horas para 4 paradas"),
            "time count must match the stop count");
        check(Rejects(json.Replace("\"horas\": [\"12:00\", null]", "\"horas\": [null, \"12:00\"]"), "NP-AGR salida 1: la primera parada debe tener la hora de salida publicada"),
            "first stop needs the published departure");
        check(Rejects(json.Replace("\"codigos\": \"P-O\"", "\"codigos\": \"P-X\""), "código fuera de la leyenda (X)"), "unknown codes are rejected");
        check(Rejects(json.Replace("\"dias\": \"LunesYViernes\", \"horas\": [\"12:00\"", "\"dias\": \"Martes\", \"horas\": [\"12:00\""), "tipo de día desconocido (Martes)"),
            "unknown day types are rejected");
    }

    private static bool Rejects(string json, string fragment)
    {
        try { HorariosPublicados.Leer(json); return false; }
        catch (InvalidOperationException e) { return e.Message.Contains(fragment); }
    }
}

internal static class CalendarChecks
{
    public static async Task RunAsync(string json, Action<bool, string> check)
    {
        var service = new CatalogoService(new MemoryCatalogoRepository(Catalog.Data(Catalog.Build(json))));

        async Task<SalidasDelDiaDto> Day(string fecha) => await service.SalidasDelDiaAsync(DateOnly.Parse(fecha));
        static BloqueDelDiaDto Block(SalidasDelDiaDto d, string clave) => d.Bloques.Single(b => b.Clave == clave);
        static IEnumerable<string> Trips(BloqueDelDiaDto b, string ruta) =>
            b.Salidas.Where(s => s.RutaClave == ruta).Select(s => s.Salida.Horas[0].Hora.ToString("HH:mm"));

        var miercoles = await Day("2026-11-11");
        check(Block(miercoles, "NP-COL").Estado == EstadoDia.Opera && Trips(Block(miercoles, "NP-COL"), "NP-COL").Count() == 9, "weekday runs Monday–Friday trips");
        check(Trips(Block(miercoles, "CAR-MER"), "CAR-MER").SequenceEqual(["06:00", "13:00"]), "weekday includes Monday–Saturday trips");
        check(Block(miercoles, "NP-AGR").Salidas.Count == 0, "Agraciada does not run on Wednesday");
        check(Block(await Day("2026-11-09"), "NP-AGR").Salidas.Count == 2 && Block(await Day("2026-11-13"), "NP-AGR").Salidas.Count == 2, "Agraciada runs Monday and Friday");

        var sabado = await Day("2026-11-14");
        check(Trips(Block(sabado, "NP-COL"), "NP-COL").SequenceEqual(["05:20", "11:05", "16:25", "19:20"]), "Saturday runs Saturday trips");
        check(Trips(Block(sabado, "CAR-MER"), "CAR-MER").SequenceEqual(["13:00"]) && Trips(Block(sabado, "CAR-MER"), "MER-CAR").SequenceEqual(["17:50"]), "Saturday runs Monday–Saturday trips only");

        var domingo = await Day("2026-11-15");
        check(Trips(Block(domingo, "NP-COL"), "NP-COL").SequenceEqual(["11:05", "17:15", "19:20"]), "Sunday runs Sundays-and-holidays trips");
        check(Block(domingo, "CAR-MER").Salidas.Count == 0, "Carmelo–Mercedes does not run on Sundays");

        var feriado = await Day("2026-08-25");
        check(feriado.Feriado == "Declaratoria de la Independencia", "holiday name is reported");
        check(Trips(Block(feriado, "NP-COL"), "NP-COL").SequenceEqual(["11:05", "17:15", "19:20"]), "weekday holiday uses the Sundays-and-holidays schedule");
        check(Block(feriado, "CAR-MER").Salidas.Count == 0 && Block(feriado, "NP-AGR").Salidas.Count == 0, "Carmelo–Mercedes and Agraciada do not run on holidays");
        check(Trips(Block(await Day("2026-07-18"), "NP-COL"), "NP-COL").SequenceEqual(["11:05", "17:15", "19:20"]), "Saturday holiday uses the Sundays-and-holidays schedule");

        var despues = await Day("2026-12-21");
        check(Block(despues, "NP-COL").Estado == EstadoDia.Opera && Block(despues, "NP-COL").Salidas.Count > 0, "main block keeps running after 20/12/26 (unverified extension)");
        check(Block(despues, "CAR-MER").Estado == EstadoDia.Opera && Block(despues, "CAR-MER").Salidas.Count == 4, "Carmelo–Mercedes keeps running after 20/12/26");
        var antes = await Day("2026-03-01");
        check(Block(antes, "NP-COL").Estado == EstadoDia.FueraDeVigencia && Block(antes, "CAR-MER").Estado == EstadoDia.FueraDeVigencia, "blocks do not run before 02/03/26");
        check(Block(antes, "NP-CAR").Estado == EstadoDia.Opera, "a block without published validity is not limited by another block");
        check(Block(await Day("2026-03-02"), "NP-COL").Estado == EstadoDia.Opera && Block(await Day("2026-12-31"), "NP-COL").Estado == EstadoDia.Opera, "validity bounds are inclusive");

        var mayo = await Day("2026-05-01");
        check(mayo.Bloques.All(b => b.Estado == EstadoDia.SinServicio && b.Salidas.Count == 0), "1 May has no service in any block");
        var navidad = await Day("2026-12-25");
        check(Block(navidad, "CAR-MER").Estado == EstadoDia.SinServicio, "no-service exception wins over the holiday schedule");
        var turismo = await Day("2026-04-01");
        check(turismo.Bloques.All(b => b.Estado == EstadoDia.ConsultarAgencia && b.Salidas.Count == 0 && b.Motivo!.Contains("Turismo")), "Tourism Week asks to consult the agency, without invented trips");
        check(Block(await Day("2026-04-06"), "NP-COL").Estado == EstadoDia.Opera, "Tourism Week ends on 05/04");

        // Exceptions can target one block only.
        var sembrado = Catalog.Build(json);
        var colonia = sembrado.Bloques.Single(b => b.Clave == "NP-COL");
        sembrado.Excepciones.Add(new ExcepcionCalendario { BloqueId = colonia.Id, Desde = new DateTime(2026, 11, 11), Hasta = new DateTime(2026, 11, 11), Tipo = TipoExcepcion.SinServicio, Motivo = "Paro" });
        var porBloque = await new CatalogoService(new MemoryCatalogoRepository(Catalog.Data(sembrado))).SalidasDelDiaAsync(new DateOnly(2026, 11, 11));
        check(Block(porBloque, "NP-COL").Estado == EstadoDia.SinServicio && Block(porBloque, "CAR-MER").Estado == EstadoDia.Opera, "block exceptions do not affect other blocks");

        // Catalog view: ordered stops per route, approximate arrivals, no invented times.
        var catalogo = await service.ObtenerAsync();
        var rutas = catalogo.Bloques.SelectMany(b => b.Rutas).ToDictionary(r => r.Clave);
        check(rutas["NP-COL-P"].Paradas.Select(p => p.Nombre).SequenceEqual(["Nueva Palmira", "Polancos", "Carmelo", "Radial de Conchillas", "Colonia"])
            && rutas["NP-COL-P"].Paradas.Select(p => p.Orden).SequenceEqual([1, 2, 3, 4, 5]), "route stops are ordered locally");
        check(rutas["COL-NP-P"].Paradas.Single(p => p.Nombre == "Polancos").Orden == 4 && rutas["NP-COL-P"].Paradas.Single(p => p.Nombre == "Polancos").Orden == 2,
            "each direction has its own order for the same stop");
        var polancos = rutas["NP-COL-P"].Salidas.First();
        // FIN-017 S6: Polancos no tiene hora publicada; recibe una estimada y marcada, y las publicadas siguen sin marca.
        check(polancos.Horas.Select(h => h.Orden).SequenceEqual([1, 2, 3, 4, 5]) && polancos.Horas.Select(h => h.Estimada).SequenceEqual([false, true, false, false, false]),
            "a stop without a published time gets an estimated, flagged time");
        check(!polancos.Horas[0].Aproximada && polancos.Horas.Skip(1).All(h => h.Aproximada), "only the departure is exact; later times are approximate");
        check(catalogo.Feriados.Count == 5 && catalogo.Excepciones.Count == 4, "catalog exposes holidays and exceptions");

        var controller = new CatalogoController(service);
        check((await controller.Salidas("11/11/2026")).Result is BadRequestObjectResult && (await controller.Salidas(null)).Result is BadRequestObjectResult, "invalid dates return 400");
        check((await controller.Salidas("2026-11-11")).Result is OkObjectResult, "valid date returns 200");
        check(typeof(CatalogoController).GetCustomAttribute<AllowAnonymousAttribute>() is not null, "catalog query is public");
    }
}

internal static class GenerationChecks
{
    private static readonly GenerarServiciosDto Lunes = new()
    {
        Desde = new DateOnly(2026, 11, 9), Hasta = new DateOnly(2026, 11, 9)
    };

    public static async Task RunAsync(string json, Action<bool, string> check)
    {
        var sembrado = Catalog.Build(json);
        var datos = Catalog.Data(sembrado);
        var repo = new MemoryGeneracionRepository();
        var service = new GeneracionServiciosService(new MemoryCatalogoRepository(datos), repo);

        // Expected count: Monday trips with k published times generate k(k-1)/2 services each.
        var catalogo = new CatalogoService(new MemoryCatalogoRepository(datos));
        var dia = await catalogo.SalidasDelDiaAsync(new DateOnly(2026, 11, 9));
        // FIN-017 T11: una salida absorbida (el mismo ómnibus que otra) no genera pares propios: los genera la que la porta.
        var absorbidas = API_Berruti.Data.Catalogo.SalidasCompartidas.Resolver(datos.Rutas, datos.Salidas, datos.Horas);
        var esperado = dia.Bloques.SelectMany(b => b.Salidas).Where(s => !absorbidas.ContainsKey(s.Salida.Id))
            .Sum(s => s.Salida.Horas.Count * (s.Salida.Horas.Count - 1) / 2);

        var response = await GenerationAuditTest.Controller(service).Generar(Lunes);
        var resultado = (response.Result as OkObjectResult)?.Value as ResultadoGeneracionDto
            ?? throw new InvalidOperationException("Generation controller did not return the expected result.");
        check(resultado.ServiciosCreados == esperado && repo.Servicios.Count == esperado && esperado > 0, $"generates one service per timed stop pair ({esperado})");
        check(repo.Servicios.All(s => s.Capacidad is 28 or 42 or 46 && s.PoliticaAsiento == PoliticaAsiento.AsignacionAutomatica && s.Llegada > s.Salida && s.SalidaCatalogoId != null),
            "generated services use the route vehicle's capacity and automatic seat assignment");
        check(repo.Auditorias.Count == repo.Tramos.Count + repo.Servicios.Count &&
            repo.Auditorias.All(a => a.Actor == GenerationAuditTest.Actor && a.FechaUtc == GenerationAuditTest.FechaUtc && a.Accion == "crear") &&
            repo.Auditorias.Count(a => a.Recurso == "tramo") == repo.Tramos.Count &&
            repo.Auditorias.Count(a => a.Recurso == "servicio") == repo.Servicios.Count &&
            repo.Auditorias.All(a => a.Recurso == "tramo"
                ? repo.Tramos.Any(t => t.Id == a.Objetivo) && a.Detalle == "Tramo generado"
                : repo.Servicios.Any(s => s.Id == a.Objetivo) && a.Detalle == "Servicio generado"),
            "controller forwards its authenticated actor and UTC clock; each new resource has safe public-target audit data");

        var unauthenticatedRepo = new MemoryGeneracionRepository();
        var noActor = await GenerationAuditTest.Controller(
            new GeneracionServiciosService(new MemoryCatalogoRepository(datos), unauthenticatedRepo), incluirActor: false).Generar(Lunes);
        check(noActor.Result is UnauthorizedResult && unauthenticatedRepo.Saves == 0 && unauthenticatedRepo.Auditorias.Count == 0,
            "generation without an authenticated actor is rejected before writing");

        var actorInexistente = new MemoryGeneracionRepository { ActorInexistente = true };
        var sinUsuario = await GenerationAuditTest.Controller(new GeneracionServiciosService(new MemoryCatalogoRepository(datos), actorInexistente)).Generar(Lunes);
        check(sinUsuario.Result is UnauthorizedResult && actorInexistente.Saves == 0 && actorInexistente.Tramos.Count == 0 && actorInexistente.Servicios.Count == 0
            && actorInexistente.Salidas.Count == 0 && actorInexistente.Auditorias.Count == 0,
            "generation whose token actor no longer exists answers 401 and saves nothing (no tramos, servicios, salidas or audit)");

        var seed = new MemoryGeneracionRepository();
        var seedResultado = await new GeneracionServiciosService(new MemoryCatalogoRepository(datos), seed).GenerarAsync(Lunes);
        check(seedResultado.ServiciosCreados == esperado && seed.Servicios.Count == esperado && seed.Auditorias.Count == 0,
            "the local reset path (null actor) generates without audit rows");

        var paradas = sembrado.ParadasNuevas.ToDictionary(p => p.Nombre, p => p.Id);
        var tramo = repo.Tramos.Single(t => t.OrigenId == paradas["Nueva Palmira"] && t.DestinoId == paradas["Colonia"]);
        check(repo.Servicios.Any(s => s.TramoId == tramo.Id && s.Salida == new DateTime(2026, 11, 9, 5, 20, 0) && s.Llegada == new DateTime(2026, 11, 9, 7, 5, 0)),
            "Palmira→Colonia 05:20 arrives 07:05");
        var claveCat = sembrado.Salidas.ToDictionary(s => s.Id, s => sembrado.Rutas.Single(r => r.Id == s.RutaId).Clave);
        check(repo.Servicios.Where(s => claveCat[s.SalidaCatalogoId!] == "NP-COL" && s.Salida == new DateTime(2026, 11, 9, 5, 20, 0) && repo.Tramos.Single(t => t.Id == s.TramoId).OrigenId == paradas["Nueva Palmira"]).Count() == 3,
            "a four-stop trip yields three services from its origin");
        check(repo.Tramos.Any(t => t.OrigenId == paradas["Polancos"]) && repo.Tramos.Any(t => t.DestinoId == paradas["Polancos"]), "Polancos (estimated time) now generates services");
        check(repo.Tramos.Any(t => t.OrigenId == paradas["Ombúes"]) && repo.Tramos.Any(t => t.OrigenId == paradas["Agraciada"]) && repo.Tramos.Any(t => t.OrigenId == paradas["Conchillas"]),
            "blocks with only a first-stop hour generate services from their reference durations (FIN-017 L16)");
        check(repo.Tramos.GroupBy(t => (t.OrigenId, t.DestinoId)).All(g => g.Count() == 1), "each origin/destination pair gets one tramo");

        var antes = repo.Servicios.Count;
        var auditoriasAntesDeRepetir = repo.Auditorias.Count;
        var repetido = await GenerationAuditTest.EjecutarAsync(service, Lunes);
        check(repetido.ServiciosCreados == 0 && repetido.ServiciosExistentes == esperado && repetido.TramosCreados == 0 && repo.Servicios.Count == antes &&
            repo.Auditorias.Count == auditoriasAntesDeRepetir && repo.Saves == 1,
            "repeating a generation creates nothing");

        var mayo = await GenerationAuditTest.EjecutarAsync(service, new GenerarServiciosDto { Desde = new DateOnly(2026, 5, 1), Hasta = new DateOnly(2026, 5, 1) });
        check(mayo.ServiciosCreados == 0 && repo.Auditorias.Count == auditoriasAntesDeRepetir, "no-service days generate no audit events");

        // Existing tramos are reused, not duplicated.
        var conTramo = new MemoryGeneracionRepository();
        var existente = new Tramo { OrigenId = paradas["Nueva Palmira"], DestinoId = paradas["Colonia"] };
        conTramo.Tramos.Add(existente);
        await GenerationAuditTest.EjecutarAsync(new GeneracionServiciosService(new MemoryCatalogoRepository(datos), conTramo), Lunes);
        check(conTramo.Tramos.Count(t => t.OrigenId == existente.OrigenId && t.DestinoId == existente.DestinoId) == 1
            && conTramo.Servicios.Any(s => s.TramoId == existente.Id)
            && conTramo.Auditorias.All(a => a.Recurso != "tramo" || a.Objetivo != existente.Id)
            && conTramo.Auditorias.Count(a => a.Recurso == "servicio") == conTramo.Servicios.Count,
            "existing tramos are reused without a new tramo audit");

        foreach (var (dto, mensaje) in new (GenerarServiciosDto, string)[]
        {
            // FIN-017 T4: la capacidad la fija el vehículo y la política es siempre asiento asignado, así que ya no se piden.
            (new() { Desde = Lunes.Desde, Hasta = Lunes.Hasta, Capacidad = 40 }, "La capacidad no se informa: la define el vehículo de cada ruta."),
            (new() { Desde = Lunes.Desde, Hasta = Lunes.Hasta, PoliticaAsiento = PoliticaAsiento.SinAsiento }, "Los servicios generados asignan asiento automáticamente; no se admite otra política."),
            (new() { Desde = Lunes.Desde, Hasta = new DateOnly(2026, 11, 8) }, "La fecha hasta no puede ser anterior a la fecha desde."),
            // El tope de 31 días pasó a un año de calendario (S2: se vende hasta el 31/12/2026).
            (new() { Desde = new DateOnly(2025, 12, 30), Hasta = new DateOnly(2026, 12, 31) }, "El rango no puede superar 366 días."),
            (new() { Hasta = Lunes.Hasta }, "Las fechas desde y hasta son obligatorias.")
        })
        {
            var vacio = new MemoryGeneracionRepository();
            var respuesta = await GenerationAuditTest.Controller(new GeneracionServiciosService(new MemoryCatalogoRepository(datos), vacio)).Generar(dto);
            check(respuesta.Result is BadRequestObjectResult { Value: string texto } && texto == mensaje && vacio.Saves == 0 && vacio.Servicios.Count == 0,
                $"rejected without saving: {mensaje}");
            check(vacio.Auditorias.Count == 0, $"rejected generation has no audit events: {mensaje}");
        }
        check(await AcceptsRangeAsync(datos), "a range from today's date up to 31/12/2026 is accepted");

        var conflicto = new MemoryGeneracionRepository { FailWithConflict = true };
        var choque = await GenerationAuditTest.Controller(new GeneracionServiciosService(new MemoryCatalogoRepository(datos), conflicto)).Generar(Lunes);
        check(choque.Result is ConflictObjectResult && conflicto.Servicios.Count == 0 && conflicto.Auditorias.Count == 0, "a concurrent generation returns 409 without partial data or audit events");

        var autorizacion = typeof(GeneracionServiciosController).GetCustomAttribute<AuthorizeAttribute>();
        check(autorizacion?.Roles == "Administrador" && typeof(GeneracionServiciosController).GetCustomAttribute<AllowAnonymousAttribute>() is null,
            "only administrators generate services");
    }

    private static async Task<bool> AcceptsRangeAsync(DatosCatalogo datos)
    {
        var repo = new MemoryGeneracionRepository();
        var r = await GenerationAuditTest.EjecutarAsync(new GeneracionServiciosService(new MemoryCatalogoRepository(datos), repo), new GenerarServiciosDto
        {
            Desde = new DateOnly(2026, 11, 23), Hasta = new DateOnly(2026, 12, 31), PoliticaAsiento = PoliticaAsiento.AsignacionAutomatica
        });
        return r.ServiciosCreados > 0 && repo.Saves == 1;
    }
}
