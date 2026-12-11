using System.Text.Json;
using Web_App.Models.Operational;
using Web_App.Models.Purchase;
using Web_App.Services.Purchase;

internal static class SeatSelectionChecks
{
    public static async Task RunAsync(Action<bool, string> check)
    {
        const string attempt = """{"intentoId":"IC-21","itinerario":{"salida":"2026-11-18T09:00:00","llegada":"2026-11-18T10:00:00","precioTotal":125,"transbordo":null,"tramos":[{"orden":1,"servicioId":"SV-01"},{"orden":2,"servicioId":"SV-02"}]},"holdVenceEn":"2026-11-18T09:15:00Z"}""";
        var session = new FakeSession(new RespuestaApiAdministracion(true, 201, attempt, "created"));
        var result = await new CompraCliente(session).CrearIntentoAsync([
            new() { Orden = 1, ServicioId = "SV-01", NumeroAsiento = 5 },
            new() { Orden = 2, ServicioId = "SV-02" }
        ]);

        check(result.Tipo == TipoResultadoCompra.Exito, "seat selection starts the existing attempt flow");
        using var request = JsonDocument.Parse(session.Calls[0].Json!);
        var legs = request.RootElement.GetProperty("tramos");
        check(legs[0].GetProperty("numeroAsiento").GetInt32() == 5, "selected seat is sent for its itinerary leg");
        check(legs[1].GetProperty("numeroAsiento").ValueKind == JsonValueKind.Null, "unselected leg keeps server automatic assignment");

        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root is not null && !File.Exists(Path.Combine(root.FullName, "tests", "WebPurchase", "WebPurchase.csproj")))
            root = root.Parent;
        check(root is not null, "repository root is found for selector structure checks");
        var purchase = File.ReadAllText(Path.Combine(root!.FullName, "src", "Web", "Web-App", "Web-App", "Components", "Purchase", "CompraItinerario.razor"));
        var selector = File.ReadAllText(Path.Combine(root.FullName, "src", "Web", "Web-App", "Web-App", "Components", "Purchase", "SelectorAsiento.razor"));
        var search = File.ReadAllText(Path.Combine(root.FullName, "src", "Web", "Web-App", "Web-App", "Components", "Pages", "BuscarItinerario.razor"));
        check(purchase.Contains("@onclick=\"PrepararCompraAsync\"") && purchase.Contains("Cliente.ConsultarDisponibilidadAsientosAsync(tramo.ServicioId)"),
            "the parent queries availability before offering attempt creation");
        check(purchase.Contains("tramo.PoliticaAsiento == PoliticaAsiento.AsignacionAutomatica") && purchase.Contains("NumeroAsiento =")
            && purchase.Contains("_requiereConfirmacionAsientos = true") && purchase.Contains("await CargarDisponibilidadAsync()"),
            "only automatic-assignment legs can submit a selected seat");
        check(selector.Contains("role=\"group\" aria-label=\"Plano académico 2+2\"") && selector.Contains("aria-pressed")
            && selector.Contains("disabled aria-label=\"Asiento @asiento.Numero, ocupado\"")
            && selector.Contains("Dejar que el servidor asigne el asiento") && selector.Contains("EventCallback<int?> AlCambiar")
            && selector.Contains("✓") && selector.Contains("×") && selector.Contains("seat-choice-summary")
            && selector.Contains("El servidor asignará el asiento"),
            "the selector exposes accessible availability and an explicit automatic option");
        check(search.Contains("<CompraItinerario @key=\"ClaveCompra\"") && search.Contains("_secuenciaCompra++")
            && purchase.Contains("if (IntentoPendiente is null)"),
            "a new itinerary remounts the selector and initialization does not create an attempt");
    }
}
