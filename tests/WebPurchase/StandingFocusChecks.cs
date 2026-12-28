using System.Text.Json;
using Web_App.Components.Purchase;
using Web_App.Models.Operational;
using Web_App.Models.Purchase;

// FIN-048-02: foco en el aviso y región viva estable.
internal static class StandingFocusChecks
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    { Converters = { new System.Text.Json.Serialization.JsonStringEnumConverter(JsonNamingPolicy.CamelCase) } };
    private static string Viaje(string extra) =>
        $$"""{"salida":"2099-11-18T09:00:00","llegada":"2099-11-18T10:00:00","precioTotal":100,"transbordo":null,"tramos":[{"orden":1,"servicioId":"SV-01","tramoId":"TR-01","origen":{"id":"P1","nombre":"Ombúes"},"destino":{"id":"P2","nombre":"Colonia"},"importe":100,"politicaAsiento":"asignacionAutomatica"{{extra}}}]}""";
    private const string Rechazo = """{"codigo":"requiereViajarParado","mensaje":"m","tramos":[{"orden":1,"servicioId":"SV-01","origenNombre":"Ombúes","destinoNombre":"Colonia"}]}""";
    private static string Plano(bool libre) => $$"""{"servicioId":"SV-01","salidaId":"SA-01","asientos":[{"numero":1,"disponible":{{(libre ? "true" : "false")}}}]}""";
    private static string Intento => "{\"intentoId\":\"IC-48\",\"itinerario\":" + Viaje(",\"parado\":true") + ",\"holdVenceEn\":\"2099-11-18T09:15:00Z\"}";
    private static string Cotizado => "{\"intentoId\":\"IC-48\",\"cotizacionOriginal\":" + Viaje("") + ",\"cotizacionActual\":" + Viaje(",\"parado\":true")
        + ",\"cambioPrecio\":false,\"huellaCotizacion\":\"" + new string('a', 64) + "\",\"holdVenceEn\":\"2099-11-18T09:15:00Z\"}";

    private static async Task<(ApiFalsa, Pantalla)> AbrirAsync(string extra, bool libreAlPrincipio, bool retomada = false)
    {
        var api = new ApiFalsa();
        await api.IngresarAsync("pasajero");
        var lecturas = 0;
        api.Ruta = (k, _) => Task.FromResult(k switch
        {
            "GET /api/servicios/SV-01/asientos" => (200, Plano(libreAlPrincipio && lecturas++ == 0)),
            "POST /api/intentos-compra" => (409, Rechazo),
            "GET /api/intentos-compra/IC-48/cotizacion" => (200, Cotizado),
            _ => (404, "")
        });
        var pendiente = retomada ? JsonSerializer.Deserialize<IntentoPendienteResponseDto>("{\"intento\":" + Intento + ",\"pago\":null}", Json) : null;
        return (api, await api.MontarAsync(typeof(CompraItinerario), new() { ["Itinerario"] = JsonSerializer.Deserialize<ItinerarioDto>(Viaje(extra), Json), ["IntentoPendiente"] = pendiente }));
    }
    private static string? Titulo(Pantalla p) => p.Arbol().Todos().FirstOrDefault(n => n.Etiqueta == "legend" && n.TextoCompleto() == "Te toca ir parado")?.Valor("referencia");

    public static async Task RunAsync(Action<bool, string> check)
    {
        var (api, p) = await AbrirAsync("", libreAlPrincipio: true);
        await using (api)
        {
            await p.Clic(p.Boton("Consultar asientos")); await p.Clic(p.Boton("Iniciar compra"));
            check(Titulo(p) is not null && api.Focos.SequenceEqual([Titulo(p)!]), "FIN-048 the 409 moves the focus once to the notice");
            p.CambiosDeContenido = 0;
            await p.Marcar(p.Buscar("input", "type", "checkbox"), true);
            check(p.CambiosDeContenido == 0 && api.Focos.Count == 1, "FIN-048 checking the box neither rewrites the live region nor moves the focus");
        }
        (api, p) = await AbrirAsync("", libreAlPrincipio: true, retomada: true);
        await using (api) check(Titulo(p) is not null && api.Focos.SequenceEqual([Titulo(p)!]), "FIN-048 the notice before paying takes the focus once");
    }

    // F6: el aviso que aparece tras «Consultar asientos».
    public static async Task F6(Action<bool, string> check)
    {
        var (api, p) = await AbrirAsync(",\"disponibilidad\":\"soloParados\"", libreAlPrincipio: false);
        await using var _ = api;
        await p.Clic(p.Boton("Consultar asientos"));
        check(Titulo(p) is not null && api.Focos.SequenceEqual([Titulo(p)!]), "FIN-048 F6 the notice from the search takes the focus");
    }
}
