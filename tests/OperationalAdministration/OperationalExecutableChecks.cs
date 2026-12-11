using System.Reflection;
using System.Security.Claims;
using System.ComponentModel.DataAnnotations;
using System.Globalization;
using API_Berruti.Controllers.Operational;
using API_Berruti.DTOs.Operational;
using API_Berruti.Models.Operational;
using API_Berruti.Repositories.Operational;
using API_Berruti.Services.Operational;
using API_Berruti.Data;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Infrastructure;
using Microsoft.Extensions.DependencyInjection;

internal static class OperationalExecutableChecks
{
    public static async Task RunAsync(Action<bool, string> check)
    {
        await CheckAuthorizationAsync(check);
        await CheckServiceScheduleAsync(check);
        await CheckCatalogAuditAsync(check);
        CheckDemoScenario(check);
        CheckDepartureStopSequence(check);
        CheckDecimalRangeValidation(check);
        await ItinerarySearchChecks.RunAsync(check);
        await ServiciosFechaChecks.RunAsync(check);
        await LockTimeoutChecks.RunAsync(check);
    }

    private static async Task CheckServiceScheduleAsync(Action<bool, string> check)
    {
        var salida = new DateTime(2031, 5, 12, 23, 30, 0);
        ServicioDto Dto(DateTime llegada) => new()
        {
            TramoId = "tramo-test", Salida = salida, Llegada = llegada,
            Capacidad = 30, PoliticaAsiento = PoliticaAsiento.SinAsiento
        };

        foreach (var (name, llegada) in new[] { ("equal to", salida), ("before", salida.AddMinutes(-1)) })
        {
            var repository = new MemoryServiciosRepository();
            var rejected = false;
            try { await new ServiciosService(repository).CrearAsync(Dto(llegada), "admin-publico", DateTime.UtcNow); }
            catch (ArgumentException) { rejected = true; }
            check(rejected && repository.Services.Count == 0 && repository.SaveCount == 0,
                $"service with arrival {name} departure is rejected without writes");
        }

        var overnight = new MemoryServiciosRepository();
        var created = await new ServiciosService(overnight).CrearAsync(Dto(salida.AddMinutes(105)), "admin-publico", DateTime.UtcNow);
        check(overnight.Services.Count == 1 && overnight.SaveCount == 1 &&
            overnight.Services[0].Salida == salida && overnight.Services[0].Llegada == new DateTime(2031, 5, 13, 1, 15, 0) &&
            created.Salida == salida && created.Llegada == salida.AddMinutes(105),
            "service crossing midnight keeps departure and next-day arrival");

        var existing = new MemoryServiciosRepository();
        existing.Services.Add(new Servicio { Id = "servicio-1", TramoId = "tramo-test", Salida = salida, Llegada = salida.AddHours(1), Capacidad = 30 });
        var updateRejected = false;
        try { await new ServiciosService(existing).ActualizarAsync("servicio-1", Dto(salida), "admin-publico", DateTime.UtcNow); }
        catch (ArgumentException) { updateRejected = true; }
        check(updateRejected && existing.Services[0].Llegada == salida.AddHours(1) && existing.SaveCount == 0,
            "invalid schedule update leaves the stored service unchanged");
    }

    private static async Task CheckCatalogAuditAsync(Action<bool, string> check)
    {
        var fechaUtc = new DateTime(2031, 5, 12, 10, 30, 0, DateTimeKind.Utc);
        const string actor = "admin-publico";
        var paradas = new RecordingParadasRepository();
        var paradasService = new ParadasService(paradas);
        var paradaCreada = await paradasService.CrearAsync(new ParadaDto { Nombre = "Ombúes", Latitud = -33m, Longitud = -58m }, actor, fechaUtc);
        check(paradas.Auditorias.Count == 1 && paradas.Auditorias[0] ==
            new CatalogAudit(actor, fechaUtc, "crear", paradaCreada.Id ?? string.Empty, "Parada creada") && paradas.SaveCount == 1,
            "stop create records authenticated actor, UTC time, public target, and action in one save");

        paradas.Stops.Add(new Parada { Id = "parada-existente", Nombre = "Antes" });
        await paradasService.ActualizarAsync("parada-existente", new ParadaDto { Nombre = "Después", Latitud = -33m, Longitud = -58m }, actor, fechaUtc);
        check(paradas.Auditorias.Count == 2 && paradas.Auditorias[1] ==
            new CatalogAudit(actor, fechaUtc, "actualizar", "parada-existente", "Parada actualizada") && paradas.SaveCount == 2,
            "stop update records action and target with the catalog write");

        var savesBeforeInvalid = paradas.SaveCount;
        var stopRejected = false;
        try { await paradasService.ActualizarAsync("parada-existente", new ParadaDto { Nombre = " " }, actor, fechaUtc); }
        catch (ArgumentException) { stopRejected = true; }
        await paradasService.EliminarAsync("parada-existente");
        check(stopRejected && paradas.SaveCount == savesBeforeInvalid + 1 && paradas.Auditorias.Count == 2,
            "invalid stop update has no write and delete remains unaudited");

        var tramos = new RecordingTramosRepository();
        var tramosService = new TramosService(tramos);
        var tramoCreado = await tramosService.CrearAsync(new TramoDto { OrigenId = "origen", DestinoId = "destino" }, actor, fechaUtc);
        check(tramos.Auditorias.Single() == new CatalogAudit(actor, fechaUtc, "crear", tramoCreado.Id ?? string.Empty, "Tramo creado") && tramos.SaveCount == 1,
            "tramo create records actor and public target with its catalog write");
        tramos.Tramos.Add(new Tramo { Id = "tramo-existente", OrigenId = "origen", DestinoId = "destino" });
        await tramosService.ActualizarAsync("tramo-existente", new TramoDto { OrigenId = "origen", DestinoId = "destino" }, actor, fechaUtc);
        check(tramos.Auditorias.Count == 2 && tramos.Auditorias[1] == new CatalogAudit(actor, fechaUtc, "actualizar", "tramo-existente", "Tramo actualizado") &&
            tramos.SaveCount == 2, "tramo update is audited with its catalog write");
        await tramosService.EliminarAsync("tramo-existente", actor, fechaUtc);
        check(tramos.Tramos.All(t => t.Id != "tramo-existente") && tramos.Auditorias.Count == 3 && tramos.Auditorias[2] ==
            new CatalogAudit(actor, fechaUtc, "eliminar", "tramo-existente", "Tramo eliminado") && tramos.SaveCount == 3,
            "tramo delete records actor, UTC time, public target and action in the same save");
        var tramosAntesDeNoExistente = tramos.SaveCount;
        var tramoNoExistente = false;
        try { await tramosService.EliminarAsync("tramo-no-existe", actor, fechaUtc); } catch (KeyNotFoundException) { tramoNoExistente = true; }
        check(tramoNoExistente && tramos.SaveCount == tramosAntesDeNoExistente && tramos.Auditorias.Count == 3,
            "deleting a missing tramo throws KeyNotFound without a write or an audit row");

        var servicios = new MemoryServiciosRepository();
        var servicio = await new ServiciosService(servicios).CrearAsync(new ServicioDto
        {
            TramoId = "tramo", Salida = fechaUtc, Llegada = fechaUtc.AddHours(1), Capacidad = 20,
            PoliticaAsiento = PoliticaAsiento.SinAsiento
        }, actor, fechaUtc);
        check(servicios.Auditorias.Single() == new CatalogAudit(actor, fechaUtc, "crear", servicio.Id ?? string.Empty, "Servicio creado") && servicios.SaveCount == 1,
            "service create records actor and public target with its catalog write");
        var servicioExistente = new Servicio { Id = "servicio-existente", TramoId = "tramo", Salida = fechaUtc, Llegada = fechaUtc.AddHours(1), Capacidad = 20 };
        servicios.Services.Add(servicioExistente);
        await new ServiciosService(servicios).ActualizarAsync(servicioExistente.Id, new ServicioDto
        {
            TramoId = "tramo", Salida = fechaUtc, Llegada = fechaUtc.AddHours(2), Capacidad = 20,
            PoliticaAsiento = PoliticaAsiento.SinAsiento
        }, actor, fechaUtc);
        check(servicios.Auditorias.Count == 2 && servicios.Auditorias[1] ==
            new CatalogAudit(actor, fechaUtc, "actualizar", servicioExistente.Id, "Servicio actualizado") && servicios.SaveCount == 2,
            "service update records its public target and action");
        await new ServiciosService(servicios).EliminarAsync(servicioExistente.Id, actor, fechaUtc);
        check(servicios.Services.All(item => item.Id != servicioExistente.Id) && servicios.Auditorias.Count == 3 && servicios.Auditorias[2] ==
            new CatalogAudit(actor, fechaUtc, "eliminar", "servicio-existente", "Servicio eliminado") && servicios.SaveCount == 3,
            "service delete records actor, UTC time, public target and action in the same save");

        var tarifas = new RecordingTarifasRepository();
        var tarifa = await new TarifasService(tarifas).CrearAsync(new TarifaDto
        {
            TramoId = "tramo", Importe = 120, VigenteDesde = fechaUtc.Date, VigenteHasta = fechaUtc.Date.AddDays(1)
        }, actor, fechaUtc);
        check(tarifas.Auditorias.Single() == new CatalogAudit(actor, fechaUtc, "crear", tarifa.Id ?? string.Empty, "Tarifa creada") && tarifas.SaveCount == 1,
            "tariff create records actor and public target with its catalog write");
        tarifas.Items.Add(new Tarifa { Id = "tarifa-existente", TramoId = "tramo", Importe = 100, VigenteDesde = fechaUtc.Date, VigenteHasta = fechaUtc.Date.AddDays(1) });
        await new TarifasService(tarifas).ActualizarAsync("tarifa-existente", new TarifaDto
        {
            TramoId = "tramo", Importe = 150, VigenteDesde = fechaUtc.Date, VigenteHasta = fechaUtc.Date.AddDays(2)
        }, actor, fechaUtc);
        check(tarifas.Auditorias.Count == 2 && tarifas.Auditorias[1] ==
            new CatalogAudit(actor, fechaUtc, "actualizar", "tarifa-existente", "Tarifa actualizada") && tarifas.SaveCount == 2,
            "tariff update records its public target and action");
        await new TarifasService(tarifas).EliminarAsync("tarifa-existente", actor, fechaUtc);
        check(tarifas.Items.All(item => item.Id != "tarifa-existente") && tarifas.Auditorias.Count == 3 && tarifas.Auditorias[2] ==
            new CatalogAudit(actor, fechaUtc, "eliminar", "tarifa-existente", "Tarifa eliminada") && tarifas.SaveCount == 3,
            "tariff delete records actor, UTC time, public target and action in the same save");

    }

    private static void CheckDepartureStopSequence(Action<bool, string> check)
    {
        var assembly = typeof(Servicio).Assembly;
        var occurrenceType = assembly.GetType("API_Berruti.Models.Operational.ParadaSalida");
        check(occurrenceType is not null, "departure stop occurrence model exists");
        if (occurrenceType is null) return;

        var properties = occurrenceType.GetProperties().ToDictionary(property => property.Name);
        check(properties.TryGetValue("SalidaId", out var salidaId) && salidaId.PropertyType == typeof(string) &&
            properties.TryGetValue("Orden", out var order) && order.PropertyType == typeof(int) &&
            properties.TryGetValue("ParadaId", out var paradaId) && paradaId.PropertyType == typeof(string),
            "departure stop occurrence has only the approved typed key and stop reference");

        var scenario = EscenarioOperativoDemo.Construir(new DateTime(2031, 5, 12));
        var stopsProperty = scenario.GetType().GetProperty("ParadasSalida");
        var stops = (stopsProperty?.GetValue(scenario) as System.Collections.IEnumerable)?.Cast<object>().ToArray() ?? [];
        check(stops.Length == 2 && stops.All(item => (string?)properties["SalidaId"].GetValue(item) == "SA-1") &&
            stops.Select(item => (int)properties["Orden"].GetValue(item)!).SequenceEqual(new[] { 1, 2 }),
            "demo departure has two ordered stop occurrences");
        check(scenario.Servicios[0].OrdenEmbarque is null && scenario.Servicios[0].OrdenDesembarque is null &&
            scenario.Servicios[1].OrdenEmbarque == 1 && scenario.Servicios[1].OrdenDesembarque == 2 &&
            stops.Select(item => (string?)properties["ParadaId"].GetValue(item))
                .SequenceEqual(new[] { scenario.Paradas[1].Id, scenario.Paradas[2].Id }),
            "demo leaves first service bounds absent and maps second service to Radial through Colonia");
        check(scenario.Servicios[0].SalidaId is null && scenario.Servicios[0].Capacidad == 30 &&
            scenario.Servicios[0].PoliticaAsiento == PoliticaAsiento.SinAsiento &&
            scenario.Servicios[1].SalidaId == "SA-1" && scenario.Servicios[1].Capacidad == 46 &&
            scenario.Servicios[1].PoliticaAsiento == PoliticaAsiento.AsignacionAutomatica,
            "demo keeps first no-seat service unchanged and links second service to departure");
        check(properties.ContainsKey("Orden") && occurrenceType.GetProperties().Length == 3 &&
            scenario.GetType().GetConstructor(new[] { typeof(IReadOnlyList<API_Berruti.Models.Operational.Parada>),
                typeof(IReadOnlyList<API_Berruti.Models.Operational.Tramo>), typeof(IReadOnlyList<Servicio>),
                typeof(IReadOnlyList<API_Berruti.Models.Operational.Tarifa>) }) is not null,
            "scenario preserves the four-parameter positional constructor");
    }

    private static void CheckDemoScenario(Action<bool, string> check)
    {
        var date = new DateTime(2031, 5, 12, 17, 45, 0);
        var scenario = API_Berruti.Data.EscenarioOperativoDemo.Construir(date);
        check(typeof(API_Berruti.Data.EscenarioOperativo).GetConstructors().Any(constructor => constructor.GetParameters().Length == 4),
            "demo scenario preserves its original four-argument positional constructor");
        check(scenario.Paradas.Count == 3 && scenario.Tramos.Count == 2 && scenario.Servicios.Count == 2 && scenario.Tarifas.Count == 2,
            "demo scenario has 3 stops, 2 tramos, 2 services, and 2 tariffs");
        check(scenario.Paradas.Select(p => p.Nombre).SequenceEqual(["Ombúes", "Radial de Conchillas", "Colonia"]) &&
            scenario.Tramos[0].OrigenId == scenario.Paradas[0].Id && scenario.Tramos[1].DestinoId == scenario.Paradas[2].Id,
            "demo tramos connect the named stops in order");
        check(scenario.Tramos[0].DestinoId == scenario.Tramos[1].OrigenId, "demo tramos chain through the transfer stop");
        check(scenario.Servicios[0].TramoId == scenario.Tramos[0].Id && scenario.Servicios[1].TramoId == scenario.Tramos[1].Id &&
            scenario.Tarifas[0].TramoId == scenario.Tramos[0].Id && scenario.Tarifas[1].TramoId == scenario.Tramos[1].Id,
            "demo services and tariffs reference their tramo IDs");
        check(scenario.Servicios[0].PoliticaAsiento == PoliticaAsiento.SinAsiento && scenario.Servicios[0].Capacidad == 30 &&
            scenario.Servicios[1].PoliticaAsiento == PoliticaAsiento.AsignacionAutomatica && scenario.Servicios[1].Capacidad == 46,
            "demo services keep capacity and seat policies");
        var departures = scenario.GetType().GetProperty("Salidas")?.GetValue(scenario) as System.Collections.IEnumerable;
        var departure = departures?.Cast<object>().SingleOrDefault();
        var inventory = scenario.GetType().GetProperty("AsientosSalida")?.GetValue(scenario) as System.Collections.IEnumerable;
        string? DepartureId(object? value) => value?.GetType().GetProperty("Id")?.GetValue(value) as string;
        object? ServiceDepartureId(Servicio service) => service.GetType().GetProperty("SalidaId")?.GetValue(service);
        check(departure != null && DepartureId(departure) == "SA-1" &&
            Equals(departure.GetType().GetProperty("Fecha")?.GetValue(departure), DateOnly.FromDateTime(date)) &&
            ServiceDepartureId(scenario.Servicios[0]) is null && Equals(ServiceDepartureId(scenario.Servicios[1]), DepartureId(departure)),
            "demo uses one local-date departure and links only the second service");
        var seats = inventory?.Cast<object>().ToArray() ?? [];
        var seatNumbers = seats.Select(a => (int?)a.GetType().GetProperty("NumeroAsiento")?.GetValue(a)).ToArray();
        var seatDepartureIds = seats.Select(a => a.GetType().GetProperty("SalidaId")?.GetValue(a) as string).ToArray();
        check(seats.Length == 46 && seatNumbers.Order().SequenceEqual(Enumerable.Range(1, 46).Select(n => (int?)n)) &&
            seatDepartureIds.All(id => id == "SA-1") && seatDepartureIds.Distinct().Count() == 1,
            "demo departure inventory contains distinct seats 1 through 46 for the same departure");
        var secondScenario = API_Berruti.Data.EscenarioOperativoDemo.Construir(date.AddDays(1));
        var secondDeparture = (secondScenario.GetType().GetProperty("Salidas")?.GetValue(secondScenario) as System.Collections.IEnumerable)?.Cast<object>().SingleOrDefault();
        var secondSeats = (secondScenario.GetType().GetProperty("AsientosSalida")?.GetValue(secondScenario) as System.Collections.IEnumerable)?.Cast<object>().ToArray() ?? [];
        check(secondDeparture != null && !ReferenceEquals(secondDeparture, departure) && secondSeats.Length > 0 &&
            seats.Length > 0 && !ReferenceEquals(secondSeats[0], seats[0]) &&
            Equals(ServiceDepartureId(secondScenario.Servicios[1]), DepartureId(secondDeparture)),
            "separate demo fixtures do not share mutable departure or inventory instances");
        check(scenario.Servicios.All(s => s.Llegada > s.Salida && s.Salida.Date == date.Date && s.Llegada.Date == date.Date) &&
            scenario.Servicios[0].Salida == date.Date.AddHours(8) && scenario.Servicios[1].Llegada == date.Date.AddHours(10),
            "demo services run on the given date with arrival after departure");
        check(scenario.Tarifas.Select(t => t.Importe).SequenceEqual([100.00m, 250.00m]) &&
            scenario.Tarifas.All(t => t.VigenteDesde <= date.Date && t.VigenteHasta >= date.Date && t.VigenteHasta == t.VigenteDesde.AddYears(1)),
            "demo tariffs cover the service date");
    }

    private static void CheckDecimalRangeValidation(Action<bool, string> check)
    {
        var originalCulture = CultureInfo.CurrentCulture;
        var originalUiCulture = CultureInfo.CurrentUICulture;
        try
        {
            foreach (var cultureName in new[] { "es-UY", "en-US" })
            {
                var culture = CultureInfo.GetCultureInfo(cultureName);
                CultureInfo.CurrentCulture = culture;
                CultureInfo.CurrentUICulture = culture;

                var tariff = new TarifaDto { TramoId = "tramo-test", VigenteDesde = new DateTime(2031, 1, 1), VigenteHasta = new DateTime(2031, 12, 31) };
                CheckAmountBoundaries(tariff, nameof(TarifaDto.Importe), cultureName, check);
            }
        }
        finally
        {
            CultureInfo.CurrentCulture = originalCulture;
            CultureInfo.CurrentUICulture = originalUiCulture;
        }
    }

    private static void CheckAmountBoundaries(object instance, string propertyName, string cultureName, Action<bool, string> check)
    {
        foreach (var value in new[] { 0m, 100.25m, 9999999999999999.99m, -0.01m, 10000000000000000m })
            ValidateAmount(instance, propertyName, value, cultureName, check);
    }

    private static void ValidateAmount(object instance, string propertyName, decimal value, string cultureName, Action<bool, string> check)
    {
        foreach (var decimalProperty in instance.GetType().GetProperties()
                     .Where(property => property.PropertyType == typeof(decimal) && property.Name != propertyName))
            decimalProperty.SetValue(instance, 100.25m);
        instance.GetType().GetProperty(propertyName)!.SetValue(instance, value);
        try
        {
            var results = new List<ValidationResult>();
            var valid = Validator.TryValidateObject(instance, new ValidationContext(instance), results, validateAllProperties: true);
            var expectedValid = value >= 0m && value <= 9999999999999999.99m;
            check(valid == expectedValid,
                $"{instance.GetType().Name}.{propertyName} accepts {value} under {cultureName} without culture-sensitive range parsing");
        }
        catch (Exception exception)
        {
            check(false, $"{instance.GetType().Name}.{propertyName} throws {exception.GetType().Name} under {cultureName}");
        }
    }

    private static async Task CheckAuthorizationAsync(Action<bool, string> check)
    {
        var endpoints = new[]
        {
            new ControllerEndpoint("Paradas", typeof(ParadasController), typeof(IParadasService),
                async controller => await ((ParadasController)controller).Listar()),
            new ControllerEndpoint("Tramos", typeof(TramosController), typeof(ITramosService),
                async controller => await ((TramosController)controller).Listar()),
            new ControllerEndpoint("Servicios", typeof(ServiciosController), typeof(IServiciosService),
                async controller => await ((ServiciosController)controller).Listar()),
            new ControllerEndpoint("Tarifas", typeof(TarifasController), typeof(ITarifasService),
                async controller => await ((TarifasController)controller).Listar())
        };

        var services = new ServiceCollection();
        services.AddLogging();
        services.AddAuthorization();
        using var provider = services.BuildServiceProvider();
        var policyProvider = provider.GetRequiredService<IAuthorizationPolicyProvider>();
        var authorization = provider.GetRequiredService<IAuthorizationService>();

        foreach (var endpointCase in endpoints)
        {
            var actionReached = 0;
            var serviceCalls = 0;
            var attributes = endpointCase.ControllerType.GetCustomAttributes(inherit: true).OfType<IAuthorizeData>().ToArray();
            check(attributes.Length > 0, $"{endpointCase.Name} actual controller exposes authorization metadata");
            var policy = await AuthorizationPolicy.CombineAsync(policyProvider, attributes);
            check(policy is not null, $"{endpointCase.Name} actual authorization metadata produces a policy");
            if (policy is null) continue;

            var anonymous = await authorization.AuthorizeAsync(new ClaimsPrincipal(new ClaimsIdentity()), null, policy.Requirements);
            var passenger = await authorization.AuthorizeAsync(CreatePrincipal("Pasajero"), null, policy.Requirements);
            var cashier = await authorization.AuthorizeAsync(CreatePrincipal("Cobrador"), null, policy.Requirements);
            var administrator = await authorization.AuthorizeAsync(CreatePrincipal("Administrador"), null, policy.Requirements);
            check(!anonymous.Succeeded, $"{endpointCase.Name} actual policy rejects anonymous principal");
            check(!passenger.Succeeded, $"{endpointCase.Name} actual policy rejects Pasajero");
            check(!cashier.Succeeded, $"{endpointCase.Name} actual policy rejects Cobrador");
            check(administrator.Succeeded, $"{endpointCase.Name} actual policy authorizes Administrador");

            if (administrator.Succeeded)
            {
                actionReached++;
                var proxy = (CountingServiceProxy)DispatchProxy.Create(endpointCase.ServiceType, typeof(CountingServiceProxy));
                var constructor = endpointCase.ControllerType.GetConstructors().Single();
                var arguments = constructor.GetParameters().Length == 2
                    ? new object[] { proxy, TimeProvider.System }
                    : new object[] { proxy };
                var controller = Activator.CreateInstance(endpointCase.ControllerType, arguments)!;
                var actionResult = await endpointCase.Invoke(controller);
                serviceCalls += proxy.Calls;
                var result = actionResult.GetType().GetProperty("Result")?.GetValue(actionResult);
                var statusCode = (result as IStatusCodeActionResult)?.StatusCode ?? StatusCodes.Status200OK;
                check(statusCode == StatusCodes.Status200OK && actionReached == 1 && serviceCalls == 1,
                    $"{endpointCase.Name} authorized principal reaches actual controller action and service");
            }

            var deleteMethod = endpointCase.ControllerType.GetMethod("Eliminar");
            if (endpointCase.Name != "Paradas" && deleteMethod is not null)
            {
                var deleteClock = new FixedTimeProvider(new DateTimeOffset(2031, 5, 12, 10, 30, 0, TimeSpan.Zero));
                var deleter = (CountingServiceProxy)DispatchProxy.Create(endpointCase.ServiceType, typeof(CountingServiceProxy));
                var deleteController = (ControllerBase)Activator.CreateInstance(endpointCase.ControllerType, deleter, deleteClock)!;
                deleteController.ControllerContext = new ControllerContext
                {
                    HttpContext = new DefaultHttpContext { User = CreatePrincipal("Administrador", includeNameIdentifier: false) }
                };
                var deleteDenied = await (Task<IActionResult>)deleteMethod.Invoke(deleteController, ["id-1"])!;
                check((deleteDenied as IStatusCodeActionResult)?.StatusCode == StatusCodes.Status401Unauthorized && deleter.Calls == 0,
                    $"{endpointCase.Name} delete rejects a missing actor before calling its service");
                deleteController.ControllerContext.HttpContext.User = CreatePrincipal("Administrador");
                var deleteAccepted = await (Task<IActionResult>)deleteMethod.Invoke(deleteController, ["id-1"])!;
                var deleteArguments = deleter.LastArguments;
                check(deleteAccepted is NoContentResult && deleter.Calls == 1 && deleteArguments is { Length: 3 } &&
                    Equals(deleteArguments[0], "id-1") && Equals(deleteArguments[1], "operational-test-user") &&
                    Equals(deleteArguments[2], deleteClock.GetUtcNow().UtcDateTime),
                    $"{endpointCase.Name} delete forwards id, authenticated actor and server UTC time");
            }

            var createMethod = endpointCase.ControllerType.GetMethod("Crear");
            if (createMethod is null) continue;
            var requestType = createMethod.GetParameters().Single().ParameterType;
            var fixedNow = new DateTimeOffset(2031, 5, 12, 10, 30, 0, TimeSpan.Zero);
            var clock = new FixedTimeProvider(fixedNow);
            var writer = (CountingServiceProxy)DispatchProxy.Create(endpointCase.ServiceType, typeof(CountingServiceProxy));
            var controllerConstructor = endpointCase.ControllerType.GetConstructors().Single();
            var writerArguments = controllerConstructor.GetParameters().Length == 2
                ? new object[] { writer, clock }
                : new object[] { writer };
            var writeController = (ControllerBase)Activator.CreateInstance(endpointCase.ControllerType, writerArguments)!;
            writeController.ControllerContext = new ControllerContext
            {
                HttpContext = new DefaultHttpContext { User = CreatePrincipal("Administrador", includeNameIdentifier: false) }
            };
            var deniedTask = (Task)createMethod.Invoke(writeController, [Activator.CreateInstance(requestType)!])!;
            await deniedTask;
            var deniedAction = deniedTask.GetType().GetProperty("Result")!.GetValue(deniedTask)!;
            var deniedResult = deniedAction.GetType().GetProperty("Result")!.GetValue(deniedAction);
            check((deniedResult as IStatusCodeActionResult)?.StatusCode == StatusCodes.Status401Unauthorized && writer.Calls == 0,
                $"{endpointCase.Name} write rejects a missing actor before calling its service");

            writeController.ControllerContext.HttpContext.User = CreatePrincipal("Administrador");
            var acceptedTask = (Task)createMethod.Invoke(writeController, [Activator.CreateInstance(requestType)!])!;
            await acceptedTask;
            var forwarded = writer.LastArguments;
            check(writer.Calls == 1 && forwarded is { Length: 3 } &&
                Equals(forwarded[1], "operational-test-user") && Equals(forwarded[2], fixedNow.UtcDateTime),
                $"{endpointCase.Name} write forwards authenticated actor and server UTC time");
        }
    }

    private static ClaimsPrincipal CreatePrincipal(string role, bool includeNameIdentifier = true) => new(new ClaimsIdentity(
        includeNameIdentifier
            ? [new Claim(ClaimTypes.NameIdentifier, "operational-test-user"), new Claim(ClaimTypes.Role, role)]
            : [new Claim(ClaimTypes.Role, role)], "operational-test"));

    private sealed record ControllerEndpoint(string Name, Type ControllerType, Type ServiceType,
        Func<object, Task<object>> Invoke);

}

public class CountingServiceProxy : DispatchProxy
{
    public int Calls { get; private set; }
    public object?[]? LastArguments { get; private set; }

    protected override object? Invoke(MethodInfo? targetMethod, object?[]? args)
    {
        Calls++;
        LastArguments = args;
        var returnType = targetMethod?.ReturnType ?? throw new InvalidOperationException("Controller service method was not resolved.");
        if (returnType == typeof(Task)) return Task.CompletedTask;
        if (!returnType.IsGenericType || returnType.GetGenericTypeDefinition() != typeof(Task<>))
            throw new InvalidOperationException($"Unexpected fake service return type {returnType}.");

        var resultType = returnType.GetGenericArguments()[0];
        object? result = null;
        if (resultType.IsGenericType && resultType.GetGenericTypeDefinition() == typeof(IReadOnlyList<>))
            result = Array.CreateInstance(resultType.GetGenericArguments()[0], 0);
        else if (!resultType.IsAbstract && !resultType.IsInterface)
            result = Activator.CreateInstance(resultType);
        return typeof(Task).GetMethod(nameof(Task.FromResult))!.MakeGenericMethod(resultType).Invoke(null, [result]);
    }
}

internal sealed class FixedTimeProvider(DateTimeOffset now) : TimeProvider
{
    public override DateTimeOffset GetUtcNow() => now;
}

internal sealed class MemoryServiciosRepository : IServiciosRepository
{
    public List<Servicio> Services { get; } = [];
    public List<CatalogAudit> Auditorias { get; } = [];
    public int SaveCount { get; private set; }
    public int ListCalls { get; private set; }

    public Task<List<Servicio>> ListarAsync(DateOnly? dia = null)
    {
        ListCalls++;
        var query = dia is { } d ? Services.Where(s => DateOnly.FromDateTime(s.Salida) == d) : Services.AsEnumerable();
        return Task.FromResult(query.OrderBy(s => s.Salida).ToList());
    }
    public Task<Servicio?> BuscarAsync(string id) => Task.FromResult(Services.FirstOrDefault(s => s.Id == id));
    public Task<bool> ExisteTramoAsync(string tramoId) => Task.FromResult(true);
    public Task AgregarAsync(Servicio servicio) { Services.Add(servicio); return Task.CompletedTask; }
    public Task GuardarConAuditoriaAsync(string actor, DateTime fechaUtc, string accion, string objetivo, string detalle)
    {
        Auditorias.Add(new CatalogAudit(actor, fechaUtc, accion, objetivo, detalle));
        SaveCount++;
        return Task.CompletedTask;
    }
    public Task EliminarAsync(Servicio servicio) { Services.Remove(servicio); return Task.CompletedTask; }
}

internal sealed class RecordingTramosRepository : ITramosRepository
{
    public List<Tramo> Tramos { get; } = [];
    public List<CatalogAudit> Auditorias { get; } = [];
    public int SaveCount { get; private set; }
    public Task<List<Tramo>> ListarAsync() => Task.FromResult(Tramos);
    public Task<Tramo?> BuscarAsync(string id) => Task.FromResult(Tramos.FirstOrDefault(tramo => tramo.Id == id));
    public Task<bool> ExisteParadaAsync(string id) => Task.FromResult(true);
    public Task<Parada?> BuscarParadaAsync(string id) => Task.FromResult<Parada?>(null);
    public Task AgregarAsync(Tramo tramo) { Tramos.Add(tramo); return Task.CompletedTask; }
    public Task GuardarConAuditoriaAsync(string actor, DateTime fechaUtc, string accion, string objetivo, string detalle)
    {
        Auditorias.Add(new CatalogAudit(actor, fechaUtc, accion, objetivo, detalle));
        SaveCount++;
        return Task.CompletedTask;
    }
    public Task EliminarAsync(Tramo tramo) { Tramos.Remove(tramo); return Task.CompletedTask; }
}

internal sealed class RecordingTarifasRepository : ITarifasRepository
{
    public List<Tarifa> Items { get; } = [];
    public List<CatalogAudit> Auditorias { get; } = [];
    public int SaveCount { get; private set; }
    public Task<List<Tarifa>> ListarAsync() => Task.FromResult(Items);
    public Task<Tarifa?> BuscarAsync(string id) => Task.FromResult(Items.FirstOrDefault(tarifa => tarifa.Id == id));
    public Task<bool> ExisteTramoAsync(string tramoId) => Task.FromResult(true);
    public Task AgregarAsync(Tarifa tarifa) { Items.Add(tarifa); return Task.CompletedTask; }
    public Task GuardarConAuditoriaAsync(string actor, DateTime fechaUtc, string accion, string objetivo, string detalle)
    {
        Auditorias.Add(new CatalogAudit(actor, fechaUtc, accion, objetivo, detalle));
        SaveCount++;
        return Task.CompletedTask;
    }
    public Task EliminarAsync(Tarifa tarifa) { Items.Remove(tarifa); return Task.CompletedTask; }
}

internal sealed record CatalogAudit(string Actor, DateTime FechaUtc, string Accion, string Objetivo, string Detalle);

internal sealed class RecordingParadasRepository : IParadasRepository
{
    public List<Parada> Stops { get; } = [];
    public List<CatalogAudit> Auditorias { get; } = [];
    public int SaveCount { get; private set; }

    public Task<List<Parada>> ListarAsync() => Task.FromResult(Stops);
    public Task<Parada?> BuscarAsync(string id) => Task.FromResult(Stops.FirstOrDefault(parada => parada.Id == id));
    public Task AgregarAsync(Parada parada) { Stops.Add(parada); return Task.CompletedTask; }
    public Task GuardarAsync() { SaveCount++; return Task.CompletedTask; }
    public Task GuardarConAuditoriaAsync(string actor, DateTime fechaUtc, string accion, string objetivo, string detalle)
    {
        Auditorias.Add(new CatalogAudit(actor, fechaUtc, accion, objetivo, detalle));
        SaveCount++;
        return Task.CompletedTask;
    }
    public Task EliminarAsync(Parada parada) { Stops.Remove(parada); return Task.CompletedTask; }
}
