using System.Reflection;
using System.Text.Json;
using Web_App.Components.Purchase;
using Web_App.Models.Operational;
using Web_App.Models.Purchase;
using Web_App.Services.Purchase;

internal static class CreationRetryChecks
{
    private const BindingFlags Members = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
    private const string Attempt = """{"intentoId":"IC-22","itinerario":{"salida":"2026-11-18T09:00:00","llegada":"2026-11-18T10:00:00","precioTotal":125,"transbordo":null,"tramos":[{"orden":1,"servicioId":"SV-01"}]},"holdVenceEn":"2026-11-18T09:15:00Z"}""";
    private const string Quote = """{"intentoId":"IC-22","cotizacionOriginal":{"salida":"2026-11-18T09:00:00","llegada":"2026-11-18T10:00:00","precioTotal":125,"transbordo":null,"tramos":[]},"cotizacionActual":{"salida":"2026-11-18T09:00:00","llegada":"2026-11-18T10:00:00","precioTotal":125,"transbordo":null,"tramos":[]},"cambioPrecio":false,"huellaCotizacion":"aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa","holdVenceEn":"2026-11-18T09:15:00Z"}""";

    public static async Task RunAsync(Action<bool, string> check)
    {
        var session = new FakeSession(
            new(true, 200, "{\"servicioId\":\"SV-01\",\"salidaId\":\"SA-01\",\"asientos\":[{\"numero\":1,\"disponible\":true}]}", "ok"),
            new(false, null, null, "sin red"),
            new(true, 200, Quote, "ok"));
        var component = new CompraItinerario();
        Set(component, "Itinerario", new ItinerarioDto
        {
            Tramos = [new() { Orden = 1, ServicioId = "SV-01", PoliticaAsiento = PoliticaAsiento.AsignacionAutomatica }]
        });
        Set(component, "Sesion", session);
        Set(component, "Cliente", new CompraCliente(session));

        await Invoke(component, "PrepararCompraAsync");
        await Invoke(component, "CambiarAsiento", 1, (int?)1);
        await Invoke(component, "CrearIntentoAsync");
        check(session.Calls.Count == 2 && session.Calls[1].Metodo == HttpMethod.Post,
            "an ambiguous create waits without another request or a cotization");
        check(component.GetType().GetField("_intento", Members)!.GetValue(component) is null,
            "an ambiguous create does not expose an attempt before API confirmation");

        await Invoke(component, "CambiarAsiento", 1, (int?)null);
        var selected = ReadField<Dictionary<int, int>>(component, "_asientosElegidos");
        check(selected.TryGetValue(1, out var frozenSeat) && frozenSeat == 1,
            "seat changes are ignored while the ambiguous request is frozen");
        var response = new TaskCompletionSource<RespuestaApiAdministracion>(TaskCreationOptions.RunContinuationsAsynchronously);
        session.Handler = (method, route, _) => route == "/api/intentos-compra"
            ? response.Task : Task.FromResult(new RespuestaApiAdministracion(true, 200, Quote, "ok"));
        var retry = Invoke(component, "ReintentarCreacionAsync");
        check(!retry.IsCompleted && session.Calls.Count == 3,
            "explicit retry starts one request and marks the component busy");
        await Invoke(component, "ReintentarCreacionAsync");
        check(session.Calls.Count == 3, "a second click cannot start a parallel retry");
        response.SetResult(new(true, 201, Attempt, "created"));
        await retry;
        check(session.Calls.Count == 4 && session.Calls[2].Metodo == HttpMethod.Post
            && session.Calls[2].Json == session.Calls[1].Json,
            "explicit retry sends the exact same creation key and ordered payload");
        using var request = JsonDocument.Parse(session.Calls[1].Json!);
        check(request.RootElement.GetProperty("claveCreacion").GetGuid() != Guid.Empty
            && request.RootElement.GetProperty("tramos")[0].GetProperty("numeroAsiento").GetInt32() == 1,
            "the frozen request includes one stable key and the selected seat");
        check(ReadField<IniciarIntentoCompraResponseDto?>(component, "_intento")?.IntentoId == "IC-22"
            && session.Calls[3].Ruta.EndsWith("/cotizacion", StringComparison.Ordinal),
            "a confirmed retry continues the existing quote flow");
        var callCount = session.Calls.Count;
        await Invoke(component, "ReintentarCreacionAsync");
        check(session.Calls.Count == callCount, "a completed attempt cannot be retried again");

        await RunAmbiguousRetryAsync(check,
            new(true, 201, Attempt.Replace("\"intentoId\":\"IC-22\"", "\"intentoId\":\"\""), "malformed success"),
            "successful response without a valid attempt ID");
        await RunAmbiguousRetryAsync(check, new(false, 503, null, "server error"), "HTTP 503 response");
    }

    private static async Task RunAmbiguousRetryAsync(Action<bool, string> check, RespuestaApiAdministracion ambiguous, string scenario)
    {
        var session = new FakeSession(ambiguous, new(true, 201, Attempt, "created"), new(true, 200, Quote, "ok"));
        var component = new CompraItinerario();
        Set(component, "Itinerario", new ItinerarioDto
        {
            Tramos = [new() { Orden = 1, ServicioId = "SV-01", PoliticaAsiento = PoliticaAsiento.SinAsiento }]
        });
        Set(component, "Sesion", session);
        Set(component, "Cliente", new CompraCliente(session));

        await Invoke(component, "PrepararCompraAsync");
        check(session.Calls.Count == 1 && ReadField<bool>(component, "_creacionAmbigua")
            && component.GetType().GetField("_intento", Members)!.GetValue(component) is null,
            $"{scenario} preserves the ambiguous attempt without exposing an unconfirmed result");
        var originalJson = session.Calls[0].Json;
        await Invoke(component, "ReintentarCreacionAsync");
        check(session.Calls[1].Metodo == HttpMethod.Post && session.Calls[1].Json == originalJson,
            $"{scenario} retry reuses the exact creation key and payload");
        check(ReadField<IniciarIntentoCompraResponseDto?>(component, "_intento")?.IntentoId == "IC-22",
            $"{scenario} retry continues only after a valid API response");
    }

    private static void Set(object target, string property, object value) =>
        target.GetType().GetProperty(property, Members)!.SetValue(target, value);

    private static T ReadField<T>(object target, string name) =>
        (T)target.GetType().GetField(name, Members)!.GetValue(target)!;

    private static async Task Invoke(object target, string name, params object?[] arguments) =>
        await (Task)target.GetType().GetMethod(name, Members)!.Invoke(target, arguments)!;
}
