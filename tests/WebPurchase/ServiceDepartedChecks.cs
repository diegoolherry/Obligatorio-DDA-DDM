using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using System.Reflection;
using Web_App.Components.Purchase;
using Web_App.Models.Operational;
using Web_App.Models.Purchase;
using Web_App.Services.Authentication;
using Web_App.Services.Purchase;

// FIN-047: la compra informa que el servicio ya salió, ofrece buscar otro viaje y no ofrece reintentos que no pueden andar.
internal static class ServiceDepartedChecks
{
    private const BindingFlags Members = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
    private const string Api = "El servicio ya salió; no se puede comprar.";
    private const string Aviso = "Este servicio ya salió y no se puede comprar. Buscá otro viaje.";
    private const string Buscar = ">Buscar otro viaje<";
    private const string CancelarYBuscar = ">Cancelar compra y buscar otro viaje<";
    private const string Verificar = ">Verificar pago<";
    private const string Attempt = """{"intentoId":"IC-47","itinerario":{"salida":"2026-11-18T09:00:00","llegada":"2026-11-18T10:00:00","precioTotal":125,"transbordo":null,"tramos":[{"orden":1,"servicioId":"SV-01","tramoId":"TR-01"}]},"holdVenceEn":"2099-11-18T09:15:00Z"}""";
    private const string Quote = """{"intentoId":"IC-47","cotizacionOriginal":{"salida":"2026-11-18T09:00:00","llegada":"2026-11-18T10:00:00","precioTotal":125,"transbordo":null,"tramos":[]},"cotizacionActual":{"salida":"2026-11-18T09:00:00","llegada":"2026-11-18T10:00:00","precioTotal":125,"transbordo":null,"tramos":[]},"cambioPrecio":false,"huellaCotizacion":"aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa","holdVenceEn":"2099-11-18T09:15:00Z"}""";

    private static string Payment(string estado) =>
        $$"""{"pagoId":"PG-47","intentoId":"IC-47","estado":"{{estado}}","importe":125,"moneda":"UYU","checkoutUrl":"https://checkout.test/47","holdVenceEn":"2099-11-18T09:15:00Z"}""";
    private static RespuestaApiAdministracion Rejected(int status, string reason) => new(false, status, null, "La API no pudo completar la operación.", reason);
    private static RespuestaApiAdministracion Ok(string body) => new(true, 200, body, "ok");

    public static async Task RunAsync(Action<bool, string> check)
    {
        // Crear el intento: 400.
        foreach (var politica in new[] { PoliticaAsiento.SinAsiento, PoliticaAsiento.AsignacionAutomatica })
        {
            var session = politica == PoliticaAsiento.SinAsiento
                ? new FakeSession(Rejected(400, Api))
                : new FakeSession(Ok("""{"servicioId":"SV-01","salidaId":"SA-01","asientos":[{"numero":1,"disponible":true}]}"""), Rejected(400, Api));
            await using var view = await View.OpenAsync(session, politica);
            await view.Do("PrepararCompraAsync");
            if (politica == PoliticaAsiento.AsignacionAutomatica) await view.Do("CrearIntentoAsync");
            var html = await view.Html();
            check(html.Contains(Aviso) && html.Contains(Buscar), $"a departed service on create is reported with a new search ({politica})");
            check(!html.Contains(">Iniciar compra<") && !html.Contains("asientos<") && !html.Contains("Reintentar")
                && !html.Contains("Cancelar compra") && !html.Contains(Verificar) && !html.Contains("Disponibilidad de asientos"),
                $"a departed service on create offers no action that cannot succeed ({politica})");
        }

        // Reintento de un resultado ambiguo.
        var ambiguous = new FakeSession(new RespuestaApiAdministracion(false, 503, null, "x"), Rejected(400, Api));
        await using (var view = await View.OpenAsync(ambiguous, PoliticaAsiento.SinAsiento))
        {
            await view.Do("PrepararCompraAsync");
            await view.Do("ReintentarCreacionAsync");
            var html = await view.Html();
            check(html.Contains(Aviso) && html.Contains(Buscar) && !html.Contains("Reintentar el mismo intento"),
                "a departed service on an ambiguous create retry stops offering the retry");
        }

        // Cotizar: 409, con un intento existente que se puede cancelar.
        var quoted = new FakeSession(Rejected(409, Api), new RespuestaApiAdministracion(true, 204, null, "ok"));
        await using (var view = await View.OpenAsync(quoted, PoliticaAsiento.SinAsiento, pago: "null"))
        {
            var html = await view.Html();
            check(html.Contains(Aviso) && html.Contains(CancelarYBuscar), "a departed service on quote offers to cancel and search again");
            check(!html.Contains("Reintentar consulta de precio") && !html.Contains("Acepto el precio") && !html.Contains(Verificar),
                "a departed service on quote offers no price retry");
            await view.Do("PedirConfirmacionCancelacion");
            await view.Do("CancelarCompraAsync");
            check(quoted.Calls.Count == 2 && quoted.Calls[1].Ruta == "/api/intentos-compra/IC-47/cancelacion",
                "the attempt of a departed service can still be cancelled");
        }

        // Iniciar el pago: 409, sin volver a cotizar y con sincronización disponible.
        var paying = new FakeSession(Ok(Quote), Rejected(409, Api), Rejected(404, ""), Ok($$"""{"pago":{{Payment("pendiente")}},"compra":null}"""));
        await using (var view = await View.OpenAsync(paying, PoliticaAsiento.SinAsiento, pago: "null"))
        {
            await view.Do("AceptarAsync");
            var html = await view.Html();
            check(paying.Calls.Count == 2, "a departed service on payment start does not request the quote again");
            check(html.Contains(Aviso) && html.Contains(CancelarYBuscar) && html.Contains(Verificar),
                "a departed service on payment start keeps cancel and verify");
            check(!html.Contains("Reintentar consulta de precio") && !html.Contains("Acepto el precio")
                && !html.Contains("No se pudo cargar la cotización"), "a departed service on payment start offers no retry");
            await view.Do("SincronizarAsync");
            html = await view.Html();
            check(html.Contains(Aviso) && html.Contains(Verificar) && !html.Contains("Reintentar consulta de precio"),
                "a failed verification keeps the departed state");
            await view.Do("SincronizarAsync");
            html = await view.Html();
            check(paying.Calls[3].Ruta == "/api/intentos-compra/IC-47/pagos/sincronizar" && html.Contains(Aviso)
                && html.Contains(Verificar) && html.Contains(CancelarYBuscar) && !html.Contains("checkout.test"),
                "a pending payment of a departed service stays verifiable and cancellable without reoffering the checkout");
        }

        // El 409 del pago fue por precio y al recotizar el servicio ya salió.
        var requoted = new FakeSession(Ok(Quote), Rejected(409, "El precio cambió."), Rejected(409, Api));
        await using (var view = await View.OpenAsync(requoted, PoliticaAsiento.SinAsiento, pago: "null"))
        {
            await view.Do("AceptarAsync");
            var html = await view.Html();
            check(html.Contains(Aviso) && !html.Contains("No se pudo cargar la cotización") && !html.Contains("Reintentar consulta de precio"),
                "a departure found while requoting is reported as departed");
        }

        // Reintento tras un pago rechazado.
        var rejected = new FakeSession(Rejected(409, Api));
        await using (var view = await View.OpenAsync(rejected, PoliticaAsiento.SinAsiento, pago: Payment("rechazado")))
        {
            await view.Do("CargarCotizacionAsync");
            var html = await view.Html();
            check(html.Contains(Aviso) && html.Contains(CancelarYBuscar) && !html.Contains("Revisar cotización para reintentar")
                && !html.Contains("Reintentar consulta de precio"), "a rejected payment of a departed service offers no retry");
        }

        // El pago que se verifica tras el aviso de salida resulta rechazado: no se vuelve a ofrecer pagar.
        var rejectedAfter = new FakeSession(Ok(Quote), Rejected(409, Api), Ok($$"""{"pago":{{Payment("rechazado")}},"compra":null}"""));
        await using (var view = await View.OpenAsync(rejectedAfter, PoliticaAsiento.SinAsiento, pago: "null"))
        {
            await view.Do("AceptarAsync");
            await view.Do("SincronizarAsync");
            var html = await view.Html();
            check(html.Contains(Aviso) && html.Contains(CancelarYBuscar) && !html.Contains("Acepto el precio"),
                "a payment rejected after the departure notice does not offer to accept the price again");
        }

        // La respuesta marca que el viaje de un pago pendiente ya salió: aviso, cancelar y verificar, sin checkout.
        var departed = Payment("pendiente").Replace("\"https://checkout.test/47\"", "null").Replace("}", ",\"servicioSalido\":true}");
        var sync = Ok($$"""{"pago":{{departed}},"compra":null}""");
        foreach (var (nombre, session, pago, accion) in new (string, FakeSession, string, string?)[]
        {
            ("retomar el pendiente", new FakeSession(sync), departed, null),
            ("retomar el pendiente sin poder verificar", new FakeSession(Rejected(503, "")), departed, null),
            ("iniciar el pago", new FakeSession(Ok(Quote), Ok(departed)), "null", "AceptarAsync"),
            ("sincronizar", new FakeSession(Ok(Quote), Ok(Payment("pendiente")), sync), "null", "SincronizarAsync"),
        })
        {
            await using var view = await View.OpenAsync(session, PoliticaAsiento.SinAsiento, pago: pago);
            if (nombre == "sincronizar") await view.Do("AceptarAsync");
            if (accion is not null) await view.Do(accion);
            var html = await view.Html();
            check(html.Contains(Aviso) && html.Contains(CancelarYBuscar) && html.Contains(Verificar) && !html.Contains("Abrir checkout")
                && !html.Contains("Reintentar consulta de precio") && !html.Contains("Acepto el precio"),
                $"a departed pending payment shows the notice with cancel and verify only ({nombre})");
        }
        await using (var view = await View.OpenAsync(new FakeSession(Ok(Quote), Ok(Payment("pendiente"))), PoliticaAsiento.SinAsiento, pago: "null"))
        {
            await view.Do("AceptarAsync");
            var html = await view.Html();
            check(!html.Contains(Aviso) && html.Contains("Abrir checkout TEST") && html.Contains(">Cancelar compra<"),
                "a pending payment of a trip that has not departed keeps its checkout link");
        }

        // Preservación: otros 400 y 409, y el mismo texto con otro estado.
        foreach (var reply in new[] { Rejected(400, "El servicio SV-01 no admite elegir asiento."), Rejected(409, Api), Rejected(500, Api), Rejected(400, Api + " Extra") })
        {
            var session = new FakeSession(reply);
            await using var view = await View.OpenAsync(session, PoliticaAsiento.SinAsiento);
            await view.Do("PrepararCompraAsync");
            var html = await view.Html();
            check(!html.Contains(Aviso) && !html.Contains(Buscar) && !html.Contains(reply.MotivoApi!),
                $"create {reply.EstadoHttp} without the departure contract keeps its message");
        }
        var otherQuote = new FakeSession(Rejected(409, "El intento venció o la selección ya no está disponible."));
        await using (var view = await View.OpenAsync(otherQuote, PoliticaAsiento.SinAsiento, pago: "null"))
        {
            var html = await view.Html();
            check(!html.Contains(Aviso) && html.Contains("La API no pudo completar la compra.")
                && html.Contains("Reintentar consulta de precio") && html.Contains(">Cancelar compra<"),
                "another quote 409 keeps its message and retry");
        }
        var otherPayment = new FakeSession(Ok(Quote), Rejected(409, "x"), Rejected(409, "y"));
        await using (var view = await View.OpenAsync(otherPayment, PoliticaAsiento.SinAsiento, pago: "null"))
        {
            await view.Do("AceptarAsync");
            var html = await view.Html();
            check(!html.Contains(Aviso) && html.Contains("No se pudo cargar la cotización vigente. No se inició otro pago.")
                && html.Contains("Reintentar consulta de precio"), "another payment 409 keeps its message and retry");
        }
    }

    // Renderiza el componente, ejecuta sus acciones y devuelve el HTML resultante.
    private sealed class View : IAsyncDisposable
    {
        private HtmlRenderer renderer = null!;
        private Microsoft.AspNetCore.Components.Web.HtmlRendering.HtmlRootComponent root;
        private CompraItinerario component = null!;

        public static async Task<View> OpenAsync(FakeSession session, PoliticaAsiento politica, string? pago = null)
        {
            var services = new ServiceCollection().AddLogging().AddSingleton<ISesionCliente>(session)
                .AddSingleton(new CompraCliente(session)).BuildServiceProvider();
            var view = new View { renderer = new HtmlRenderer(services, services.GetRequiredService<Microsoft.Extensions.Logging.ILoggerFactory>()) };
            var itinerario = new ItinerarioDto { Tramos = [new() { Orden = 1, ServicioId = "SV-01", PoliticaAsiento = politica }] };
            var pendiente = pago is null ? null : System.Text.Json.JsonSerializer.Deserialize<IntentoPendienteResponseDto>(
                $$"""{"intento":{{Attempt}},"pago":{{pago}}}""", Options);
            RenderFragment content = builder =>
            {
                builder.OpenComponent<CompraItinerario>(0);
                builder.AddComponentParameter(1, "Itinerario", pendiente?.Intento.Itinerario ?? itinerario);
                builder.AddComponentParameter(2, "IntentoPendiente", pendiente);
                builder.AddComponentReferenceCapture(3, instance => view.component = (CompraItinerario)instance);
                builder.CloseComponent();
            };
            view.root = await view.renderer.Dispatcher.InvokeAsync(async () =>
            {
                var rendered = await view.renderer.RenderComponentAsync<Host>(ParameterView.FromDictionary(
                    new Dictionary<string, object?> { ["Content"] = content }));
                await rendered.QuiescenceTask;
                return rendered;
            });
            return view;
        }

        public Task Do(string name) => renderer.Dispatcher.InvokeAsync(async () =>
        {
            var result = typeof(CompraItinerario).GetMethod(name, Members)!.Invoke(component, null);
            if (result is Task task) await task;
            typeof(ComponentBase).GetMethod("StateHasChanged", Members)!.Invoke(component, null);
        });

        public Task<string> Html() => renderer.Dispatcher.InvokeAsync(() => System.Net.WebUtility.HtmlDecode(root.ToHtmlString()));

        public ValueTask DisposeAsync() => renderer.DisposeAsync();

        private static readonly System.Text.Json.JsonSerializerOptions Options = new(System.Text.Json.JsonSerializerDefaults.Web)
        { Converters = { new System.Text.Json.Serialization.JsonStringEnumConverter(System.Text.Json.JsonNamingPolicy.CamelCase) } };
    }

    private sealed class Host : ComponentBase
    {
        [Parameter] public RenderFragment? Content { get; set; }
        protected override void BuildRenderTree(RenderTreeBuilder builder) => builder.AddContent(0, Content);
    }
}
