using System.Text.Json;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Web_App.Components.Purchase;
using Web_App.Models.Operational;
using Web_App.Models.Purchase;
using Web_App.Services.Authentication;
using Web_App.Services.Purchase;

// FIN-004 S6: tras vencer el hold, un pago rechazado no ofrece reintentar «mientras el hold siga vigente».
internal static class ExpiredHoldChecks
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { Converters = { new System.Text.Json.Serialization.JsonStringEnumConverter(JsonNamingPolicy.CamelCase) } };

    public static async Task RunAsync(Action<bool, string> check)
    {
        var vigente = await RenderRejectedAsync(DateTime.UtcNow.AddMinutes(10));
        check(vigente.Contains("El pago fue rechazado.") && vigente.Contains("mientras el hold siga vigente")
            && vigente.Contains("Revisar cotización para reintentar"),
            "a rejected payment with a live hold still offers the quote review retry");

        var vencido = await RenderRejectedAsync(DateTime.UtcNow.AddMinutes(-1));
        check(vencido.Contains("el pago fue rechazado") && vencido.Contains("No se emitieron tickets."),
            "an expired hold still reports the rejected payment and that no tickets were issued");
        check(!vencido.Contains("mientras el hold siga vigente") && !vencido.Contains("Revisar cotización para reintentar"),
            "an expired hold with a rejected payment neither offers the retry nor the live-hold sentence");
        check(vencido.Contains("El hold venció") && vencido.Contains("Volver a itinerarios"),
            "an expired hold explains the expiry and keeps the way back to itineraries");
    }

    private static async Task<string> RenderRejectedAsync(DateTime holdVenceEn)
    {
        var hold = holdVenceEn.ToString("yyyy-MM-ddTHH:mm:ssZ");
        var pending = $$$"""{"intento":{"intentoId":"IC-01","itinerario":{"salida":"2026-11-18T09:00:00","llegada":"2026-11-18T10:00:00","precioTotal":125,"transbordo":null,"tramos":[{"orden":1,"servicioId":"SV-01","tramoId":"TR-01"}]},"holdVenceEn":"{{{hold}}}"},"pago":{"pagoId":"PG-01","intentoId":"IC-01","estado":"rechazado","importe":125,"moneda":"UYU","checkoutUrl":null,"holdVenceEn":"{{{hold}}}"}}""";
        var dto = JsonSerializer.Deserialize<IntentoPendienteResponseDto>(pending, Json)!;
        var session = new FakeSession();
        var services = new ServiceCollection()
            .AddLogging()
            .AddSingleton<ISesionCliente>(session)
            .AddSingleton(new CompraCliente(session))
            .BuildServiceProvider();
        await using var renderer = new HtmlRenderer(services, services.GetRequiredService<Microsoft.Extensions.Logging.ILoggerFactory>());
        return await renderer.Dispatcher.InvokeAsync(async () =>
        {
            var root = await renderer.RenderComponentAsync<CompraItinerario>(ParameterView.FromDictionary(new Dictionary<string, object?>
            {
                ["Itinerario"] = dto.Intento.Itinerario,
                ["IntentoPendiente"] = dto
            }));
            return System.Net.WebUtility.HtmlDecode(root.ToHtmlString());
        });
    }
}
