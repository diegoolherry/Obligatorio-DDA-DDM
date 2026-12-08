using System.Reflection;
using System.Text.Json;
using Web_App.Components.Purchase;
using Web_App.Models.Operational;
using Web_App.Models.Purchase;
using Web_App.Services.Purchase;

internal static class SeatSelectionBehaviorChecks
{
    private const BindingFlags InstanceMembers = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
    private const string Attempt = """{"intentoId":"IC-22","itinerario":{"salida":"2026-11-18T09:00:00","llegada":"2026-11-18T10:00:00","precioTotal":125,"transbordo":null,"tramos":[{"orden":1,"servicioId":"SV-01"},{"orden":2,"servicioId":"SV-02"}]},"holdVenceEn":"2026-11-18T09:15:00Z"}""";
    private const string Quote = """{"intentoId":"IC-22","cotizacionOriginal":{"salida":"2026-11-18T09:00:00","llegada":"2026-11-18T10:00:00","precioTotal":125,"transbordo":null,"tramos":[]},"cotizacionActual":{"salida":"2026-11-18T09:00:00","llegada":"2026-11-18T10:00:00","precioTotal":125,"transbordo":null,"tramos":[]},"cambioPrecio":false,"huellaCotizacion":"aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa","holdVenceEn":"2026-11-18T09:15:00Z"}""";

    public static async Task RunAsync(Action<bool, string> check)
    {
        var session = new FakeSession(
            Seats("SV-01", "SA-01", """[{"numero":1,"disponible":true},{"numero":2,"disponible":false}]"""),
            Seats("SV-02", "SA-02", """[{"numero":7,"disponible":true},{"numero":8,"disponible":false}]"""),
            new(false, 409, null, "conflict"),
            Seats("SV-01", "SA-01", """[{"numero":1,"disponible":false},{"numero":2,"disponible":true}]"""),
            Seats("SV-02", "SA-02", """[{"numero":7,"disponible":true},{"numero":8,"disponible":true}]"""),
            new(true, 201, Attempt, "created"),
            new(true, 200, Quote, "ok"));
        var component = new CompraItinerario();
        SetInjectedProperty(component, "Itinerario", new ItinerarioDto
            {
                Tramos =
                [
                    new() { Orden = 1, ServicioId = "SV-01", PoliticaAsiento = PoliticaAsiento.AsignacionAutomatica },
                    new() { Orden = 2, ServicioId = "SV-02", PoliticaAsiento = PoliticaAsiento.AsignacionAutomatica }
                ]
            });
        SetInjectedProperty(component, "Sesion", session);
        SetInjectedProperty(component, "Cliente", new CompraCliente(session));

        await InvokeAsync(component, "PrepararCompraAsync");
        await InvokeAsync(component, "CambiarAsiento", 1, (int?)1);
        var selected = ReadField<Dictionary<int, int>>(component, "_asientosElegidos");
        check(selected.Count == 1 && selected.TryGetValue(1, out var firstLeg) && firstLeg == 1
            && !selected.ContainsKey(2), "choosing a seat on the first leg leaves the second leg unselected");

        await InvokeAsync(component, "CambiarAsiento", 2, (int?)7);
        check(selected.Count == 2 && selected[1] == 1 && selected[2] == 7,
            "each itinerary leg keeps its own explicit seat choice");
        await InvokeAsync(component, "CambiarAsiento", 1, (int?)2);
        check(selected[1] == 1, "an occupied seat cannot replace an existing choice");

        await InvokeAsync(component, "CrearIntentoAsync");
        check(selected.Count == 0, "a 409 clears all previously chosen seats");
        var confirmed = ReadField<HashSet<int>>(component, "_asientosConfirmados");
        check(confirmed.Count == 0, "a 409 requires confirmation again on every leg");
        var refreshed = ReadField<Dictionary<int, AsientosServicioDto>>(component, "_disponibilidadPorTramo");
        check(!refreshed[1].Asientos.Single(seat => seat.Numero == 1).Disponible
            && refreshed[1].Asientos.Single(seat => seat.Numero == 2).Disponible,
            "the conflict refresh replaces the first leg's previous availability");

        await InvokeAsync(component, "CambiarAsiento", 1, (int?)1);
        check(confirmed.Count == 0 && selected.Count == 0,
            "an invalid occupied choice is ignored without confirming that leg");
        await InvokeAsync(component, "CambiarAsiento", 1, (int?)2);
        await InvokeAsync(component, "CrearIntentoAsync");
        check(!ReadField<bool>(component, "_creacionAmbigua")
            && component.GetType().GetField("_creacionPendiente", InstanceMembers)!.GetValue(component) is null,
            "a definitive 409 releases the pending creation and hides its retry state");
        var callCountAfterConflict = session.Calls.Count;
        await InvokeAsync(component, "ReintentarCreacionAsync");
        check(session.Calls.Count == callCountAfterConflict,
            "a definitive 409 cannot invoke the ambiguous retry action");
        check(session.Calls.Count == 5, "confirming only the first leg blocks resubmission");

        await InvokeAsync(component, "CambiarAsiento", 2, (int?)7);
        await InvokeAsync(component, "CrearIntentoAsync");
        check(session.Calls.Count == 7 && session.Calls[5].Metodo == HttpMethod.Post,
            "reconfirming both legs allows a new attempt request");
        using var request = JsonDocument.Parse(session.Calls[5].Json!);
        var legs = request.RootElement.GetProperty("tramos");
        using var firstRequest = JsonDocument.Parse(session.Calls[2].Json!);
        check(firstRequest.RootElement.GetProperty("claveCreacion").GetGuid()
            != request.RootElement.GetProperty("claveCreacion").GetGuid(),
            "a new logical attempt after a conflict gets a fresh creation key");
        check(legs[0].GetProperty("numeroAsiento").GetInt32() == 2
            && legs[1].GetProperty("numeroAsiento").GetInt32() == 7,
            "the retried request carries each reconfirmed seat for its own leg");
    }

    private static RespuestaApiAdministracion Seats(string serviceId, string departureId, string seats) =>
        new(true, 200, $"{{\"servicioId\":\"{serviceId}\",\"salidaId\":\"{departureId}\",\"asientos\":{seats}}}", "ok");

    private static void SetInjectedProperty(object component, string name, object value)
    {
        var property = component.GetType().GetProperty(name, InstanceMembers)
            ?? throw new InvalidOperationException($"Injected property {name} was not generated.");
        property.SetValue(component, value);
    }

    private static T ReadField<T>(object component, string name) =>
        (T)(component.GetType().GetField(name, InstanceMembers)?.GetValue(component)
            ?? throw new InvalidOperationException($"Component field {name} was not found."));

    private static async Task InvokeAsync(object component, string name, params object?[] arguments)
    {
        var method = component.GetType().GetMethod(name, InstanceMembers)
            ?? throw new InvalidOperationException($"Component handler {name} was not found.");
        if (method.Invoke(component, arguments) is not Task task)
            throw new InvalidOperationException($"Component handler {name} did not return a Task.");
        await task;
    }
}
