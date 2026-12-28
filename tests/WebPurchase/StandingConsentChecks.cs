using System.Text.Json;
using Web_App.Components.Pages;
using Web_App.Components.Purchase;
using Web_App.Models.Operational;
using Web_App.Models.Purchase;

// FIN-048-02: guardas de la aceptación, de la verificación independiente.
internal static class StandingConsentChecks
{
    private const string Crear = "POST /api/intentos-compra", Plano1 = "GET /api/servicios/SV-01/asientos", Plano2 = "GET /api/servicios/SV-02/asientos",
        Cotizacion = "GET /api/intentos-compra/IC-48/cotizacion", Pagar = "POST /api/intentos-compra/IC-48/pagos", Sincronizar = Pagar + "/sincronizar",
        Consultar = "Consultar asientos", Iniciar = "Iniciar compra", Seguir = "Acepto el precio y continuar";
    private const string Parado = ",\"parado\":true", Solo = ",\"disponibilidad\":\"soloParados\"", Lleno = ",\"disponibilidad\":\"completo\"";
    private const string OtroRechazo = "\"No se pudo reservar un asiento para el itinerario solicitado.\"";
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    { Converters = { new System.Text.Json.Serialization.JsonStringEnumConverter(JsonNamingPolicy.CamelCase) } };

    private static Task<(int, string)> R(int estado, string cuerpo) => Task.FromResult((estado, cuerpo));
    private static string Plano(int tramo, bool libre) =>
        $$"""{"servicioId":"SV-0{{tramo}}","salidaId":"SA-01","asientos":[{"numero":1,"disponible":{{(libre ? "true" : "false")}}},{"numero":2,"disponible":false}]}""";
    private static string Viaje(params string[] extras) =>
        "{\"salida\":\"2099-11-18T09:00:00\",\"llegada\":\"2099-11-18T10:00:00\",\"precioTotal\":100,\"transbordo\":null,\"tramos\":[" + string.Join(",", extras.Select((extra, i) =>
            $$"""{"orden":{{i + 1}},"servicioId":"SV-0{{i + 1}}","tramoId":"TR-0{{i + 1}}","origen":{"id":"P{{i + 1}}","nombre":"Lugar{{i + 1}}"},"destino":{"id":"P{{i + 2}}","nombre":"Lugar{{i + 2}}"},"importe":100,"politicaAsiento":"asignacionAutomatica"{{extra}}}""")) + "]}";
    private static string Intento(params string[] extras) => "{\"intentoId\":\"IC-48\",\"itinerario\":" + Viaje(extras) + ",\"holdVenceEn\":\"2099-11-18T09:15:00Z\"}";
    private static string Cotizado(char huella, params string[] extras) => "{\"intentoId\":\"IC-48\",\"cotizacionOriginal\":" + Viaje(extras) + ",\"cotizacionActual\":" + Viaje(extras)
        + ",\"cambioPrecio\":false,\"huellaCotizacion\":\"" + new string(huella, 64) + "\",\"holdVenceEn\":\"2099-11-18T09:15:00Z\"}";
    private static string Pago(string estado) => $$"""{"pagoId":"PG-48","intentoId":"IC-48","estado":"{{estado}}","importe":100,"moneda":"UYU","holdVenceEn":"2099-11-18T09:15:00Z"}""";
    private static string Rechazo(params int[] tramos) => "{\"codigo\":\"requiereViajarParado\",\"mensaje\":\"m\",\"tramos\":["
        + string.Join(",", tramos.Select(o => $$"""{"orden":{{o}},"servicioId":"SV-0{{o}}","origenNombre":"a","destinoNombre":"b"}""")) + "]}";

    private static async Task<(ApiFalsa Api, Pantalla Pantalla)> AbrirAsync(Func<string, Task<(int, string)>?> ruta, string? viaje = null, string? pendiente = null)
    {
        var api = new ApiFalsa();
        await api.IngresarAsync("pasajero");
        api.Ruta = (clave, _) => ruta(clave);
        var retomado = pendiente is null ? null : JsonSerializer.Deserialize<IntentoPendienteResponseDto>(pendiente, Json);
        return (api, await api.MontarAsync(typeof(CompraItinerario), new()
        { ["Itinerario"] = retomado?.Intento.Itinerario ?? JsonSerializer.Deserialize<ItinerarioDto>(viaje!, Json), ["IntentoPendiente"] = retomado }));
    }
    private static Nodo? Casilla(Pantalla p) => p.Buscar("input", "type", "checkbox");
    private static bool Marcada(Pantalla p) => Casilla(p)?.Valor("checked") == "True";
    private static string Aviso(Pantalla p) => p.Arbol().Todos().FirstOrDefault(n => n.Valor("class") == "aviso-parados")?.TextoCompleto() ?? "";
    private static string[] Cuerpos(ApiFalsa api) => api.Pedidos.Where(x => x.Clave == Crear).Select(x => x.Cuerpo!).ToArray();
    private static bool Acepta(string cuerpo) => cuerpo.Contains("\"aceptaParados\":true");

    public static async Task RunAsync(Action<bool, string> check)
    {
        // Un nuevo rechazo borra la aceptación y nombra los tramos nuevos.
        var envios = 0;
        var (a, p) = await AbrirAsync(k => k == Plano1 ? R(200, Plano(1, false)) : k == Plano2 ? R(200, Plano(2, envios < 2)) : k == Crear ? R(409, ++envios == 1 ? Rechazo(1) : Rechazo(1, 2)) : null, Viaje("", ""));
        await using (a)
        {
            await p.Clic(p.Boton(Consultar)); await p.Clic(p.Boton(Iniciar)); await p.Marcar(Casilla(p), true); await p.Clic(p.Boton(Iniciar));
            check(Aviso(p).Contains("Tramo 1") && Aviso(p).Contains("Tramo 2") && !Marcada(p), "FIN-048 a new rejection names the new legs with the box unchecked");
            await p.Clic(p.Boton(Iniciar));
            check(Cuerpos(a).Length == 2, "FIN-048 the earlier acceptance does not survive a new rejection");
        }
        // Un segundo rechazo con otro tramo reemplaza la lista.
        envios = 0;
        (a, p) = await AbrirAsync(k => k == Plano1 ? R(200, Plano(1, envios != 1)) : k == Plano2 ? R(200, Plano(2, envios < 2)) : k == Crear ? R(409, Rechazo(++envios)) : null, Viaje("", ""));
        await using (a)
        {
            await p.Clic(p.Boton(Consultar)); await p.Clic(p.Boton(Iniciar)); await p.Marcar(Casilla(p), true); await p.Clic(p.Boton(Iniciar));
            check(!Aviso(p).Contains("Tramo 1") && Aviso(p).Contains("Tramo 2"), "FIN-048 a new rejection replaces the named legs");
        }
        // Asiento liberado: elegirlo y volver a «automático» pide aceptar otra vez.
        (a, p) = await AbrirAsync(k => k == Plano1 ? R(200, Plano(1, true)) : k == Crear ? R(409, Rechazo(1)) : null, Viaje(""));
        await using (a)
        {
            await p.Clic(p.Boton(Consultar)); await p.Clic(p.Boton(Iniciar)); await p.Marcar(Casilla(p), true);
            await p.Clic(p.Buscar("button", "aria-label", "Asiento 1, disponible"));
            await p.Clic(p.Boton("Dejar que el servidor asigne el asiento"));
            check(Casilla(p) is not null && !Marcada(p), "FIN-048 leaving a chosen seat asks again");
            await p.Clic(p.Boton(Iniciar));
            check(Cuerpos(a).Length == 1, "FIN-048 the acceptance from before choosing a seat is not reused");
        }
        // 409 común con asiento elegido en otro tramo y el tramo parado ya libre: sin aviso ni aceptación.
        envios = 0;
        (a, p) = await AbrirAsync(k => k == Plano1 ? R(200, Plano(1, envios != 1)) : k == Plano2 ? R(200, Plano(2, true)) : k == Crear ? R(409, ++envios == 1 ? Rechazo(1) : OtroRechazo) : null, Viaje("", ""));
        await using (a)
        {
            await p.Clic(p.Boton(Consultar)); await p.Clic(p.Boton(Iniciar));
            await p.Clic(p.Buscar("button", "aria-label", "Asiento 1, disponible")); await p.Marcar(Casilla(p), true); await p.Clic(p.Boton(Iniciar));
            check(Casilla(p) is null, "FIN-048 a leg with a freed seat leaves the notice");
            foreach (var orden in new[] { 0, 1 })
                await p.Clic(p.Arbol().Todos().Where(n => n.Etiqueta == "button" && n.TextoCompleto() == "Dejar que el servidor asigne el asiento").ElementAtOrDefault(orden));
            await p.Clic(p.Boton(Iniciar));
            check(Cuerpos(a).Length == 3 && Acepta(Cuerpos(a)[1]) && !Acepta(Cuerpos(a)[2]), "FIN-048 the seated retry carries no acceptance");
        }
        // Un tramo nombrado por la API que después no tiene lugar deja de ofrecerse.
        envios = 0;
        (a, p) = await AbrirAsync(k => k == Plano1 ? R(200, Plano(1, false)) : k == Crear ? R(409, ++envios == 1 ? Rechazo(1) : OtroRechazo) : null, Viaje(""));
        await using (a)
        {
            await p.Clic(p.Boton(Consultar)); await p.Clic(p.Boton(Iniciar)); await p.Marcar(Casilla(p), true); await p.Clic(p.Boton(Iniciar));
            check(Casilla(p) is null && p.Texto.Contains("No quedan lugares para este viaje") && p.Boton("Volver a itinerarios")?.Deshabilitado == false, "FIN-048 no place left drops the notice named by the API");
        }
        // El asiento elegido que ya no está libre se descarta aunque el rechazo no nombre su tramo.
        envios = 0;
        (a, p) = await AbrirAsync(k => k == Plano1 ? R(200, Plano(1, envios == 0)) : k == Plano2 ? R(200, Plano(2, envios == 0)) : k == Crear ? R(409, ++envios == 1 ? Rechazo(1) : OtroRechazo) : null, Viaje("", ""));
        await using (a)
        {
            await p.Clic(p.Boton(Consultar)); await p.Clic(p.Arbol().Todos().Last(n => n.Valor("aria-label") == "Asiento 1, disponible"));
            await p.Clic(p.Boton(Iniciar)); await p.Marcar(Casilla(p), true); await p.Clic(p.Boton(Iniciar));
            check(Cuerpos(a).Length == 2 && !Cuerpos(a)[1].Contains("\"numeroAsiento\":1"), "FIN-048 a chosen seat that is gone is discarded");
        }
        // Antes de pagar: intento o cotización, otra cotización y doble clic.
        (a, p) = await AbrirAsync(k => k == Plano1 ? R(200, Plano(1, true)) : k == Crear ? R(201, Intento(Parado)) : k == Cotizacion ? R(200, Cotizado('a', "")) : null, Viaje(""));
        await using (a)
        {
            await p.Clic(p.Boton(Consultar)); await p.Clic(p.Boton(Iniciar)); await p.Clic(p.Boton(Seguir));
            check(Aviso(p).Contains("Tramo 1") && a.Cantidad(Pagar) == 0, "FIN-048 a standing leg only in the attempt also needs acceptance");
        }
        var cotizaciones = 0;
        var pagos = 0;
        var demora = new TaskCompletionSource<(int, string)>();
        (a, p) = await AbrirAsync(k => k == Cotizacion ? R(200, ++cotizaciones == 1 ? Cotizado('a', Parado, "") : Cotizado('b', Parado, Parado)) : k == Pagar ? (++pagos == 1 ? R(409, "{}") : demora.Task) : null,
            pendiente: "{\"intento\":" + Intento(Parado, "") + ",\"pago\":null}");
        await using (a)
        {
            await p.Marcar(Casilla(p), true); await p.Clic(p.Boton(Seguir));
            check(Aviso(p).Contains("Tramo 2") && !Aviso(p).Contains("Tramo 1") && !Marcada(p), "FIN-048 a new quote asks for its new standing leg, unchecked");
            // Sin esperar: si la guarda falla, el pago queda retenido y la comprobación lo informa.
            _ = p.Clic(p.Boton(Seguir));
            check(a.Cantidad(Pagar) == 1, "FIN-048 the box of the previous quote does not pay the new one");
            await p.Marcar(Casilla(p), true);
            p.Confirmacion = new();
            var boton = p.Boton(Seguir);
            var primero = p.Clic(boton);
            var segundo = p.Clic(boton);
            check(a.Cantidad(Pagar) == 2, "FIN-048 a double click on pay sends one request");
            p.Confirmacion.SetResult();
            p.Confirmacion = null;
            demora.SetResult((200, Pago("pendiente")));
            await primero;
            await segundo;
        }
        await CompletoPrecargado(check);
        await Contrato409(check);
    }

    private static async Task CompletoPrecargado(Action<bool, string> check)
    {
        await using var api = new ApiFalsa();
        await api.IngresarAsync("pasajero");
        var fecha = DateTime.UtcNow.AddDays(2).ToString("yyyy-MM-dd");
        api.Ruta = (k, _) => k switch
        {
            "GET /api/paradas" => R(200, """[{"id":"P1","nombre":"Lugar1"},{"id":"P2","nombre":"Lugar2"}]"""),
            "GET /api/intentos-compra/pendiente" => R(204, ""),
            "GET /api/itinerarios" => R(200, "[" + Viaje("", Lleno).Replace("2099-11-18", fecha) + "]"),
            _ => null
        };
        var p = await api.MontarAsync(typeof(BusquedaConEnlace));
        check(p.Texto.Contains("Ese viaje está completo. Elegí otro de la lista.") && !p.Texto.Contains("Compra TEST"), "FIN-048 a link to a full trip does not open the purchase");
        check(p.Boton("Comprar este viaje") is null && p.Texto.Contains("lugares parados de Lugar2 a Lugar3"), "FIN-048 one full leg of two makes the trip Completo");
    }

    // Los parámetros de la consulta no se pueden pasar al montar la página: se fijan antes de iniciarla.
    private sealed class BusquedaConEnlace : BuscarItinerario
    {
        protected override Task OnInitializedAsync()
        {
            (OrigenConsulta, DestinoConsulta, HoraConsulta) = ("P1", "P2", "09:00");
            FechaConsulta = DateTime.UtcNow.AddDays(2).ToString("yyyy-MM-dd");
            return base.OnInitializedAsync();
        }
    }

    private static async Task Contrato409(Action<bool, string> check)
    {
        await using var api = new ApiFalsa();
        await api.IngresarAsync("pasajero");
        async Task<RespuestaApiAdministracion> Pedir(int estado, string cuerpo)
        {
            api.Ruta = (_, _) => R(estado, cuerpo);
            return await api.Sesion.SolicitarAutenticadaAsync(HttpMethod.Post, "/x", null);
        }
        check((await Pedir(409, Rechazo(1, 2))).TramosParados?.Count == 2, "FIN-048 the documented 409 exposes its legs");
        foreach (var (estado, cuerpo) in new[] { (400, Rechazo(1)), (500, Rechazo(1)), (409, Rechazo(1).Replace("requiereViajarParado", "otro")), (409, Rechazo()), (409, Rechazo(0)),
            (409, "{\"codigo\":\"requiereViajarParado\",\"tramos\":[null]}"), (409, "{\"codigo\":\"requiereViajarParado\",\"tramos\":{}}"), (409, "{\"codigo\":"), (409, "") })
            check((await Pedir(estado, cuerpo)).TramosParados is null, $"FIN-048 {estado} «{cuerpo}» exposes no legs");
    }

    public static async Task PendientesAsync(Action<bool, string> check)
    {
        await F1(check); await F2(check); await F3(check); await F4(check); await F5(check);
    }

    // F1: retomada con un pago ya iniciado que se rechaza: otro pago también pide aceptar.
    public static async Task F1(Action<bool, string> check)
    {
        foreach (var estado in new[] { "pendiente", "desconocido", "rechazado" })
        {
            var (a, p) = await AbrirAsync(k => k == Cotizacion ? R(200, Cotizado('a', Parado)) : k == Sincronizar ? R(200, "{\"pago\":" + Pago("rechazado") + ",\"compra\":null}") : k == Pagar ? R(200, Pago("pendiente")) : null,
                pendiente: "{\"intento\":" + Intento(Parado) + ",\"pago\":" + Pago(estado) + "}");
            await using var _ = a;
            await p.Clic(p.Boton("Revisar cotización para reintentar"));
            var aviso = Aviso(p);
            await p.Clic(p.Boton(Seguir));
            check(aviso.Contains("Tramo 1") && a.Cantidad(Pagar) == 0, $"FIN-048 F1 resumed as {estado}, the retry asks for the standing leg");
            await p.Marcar(Casilla(p), true); await p.Clic(p.Boton(Seguir));
            check(a.Cantidad(Pagar) == 1, $"FIN-048 F1 resumed as {estado}, accepting pays");
        }
    }

    // F2: tramo 1 lleno y asiento elegido en el tramo 2: el mensaje dice además que el tramo 1 no tiene asientos,
    // sin afirmar que no quedan lugares (un 409 común no lo demuestra).
    public static async Task F2(Action<bool, string> check)
    {
        foreach (var extra in new[] { Solo, "" })
        {
            var (a, p) = await AbrirAsync(k => k == Plano1 ? R(200, Plano(1, false)) : k == Plano2 ? R(200, Plano(2, true)) : k == Crear ? R(409, OtroRechazo) : null, Viaje(extra, ""));
            await using var _ = a;
            await p.Clic(p.Boton(Consultar)); await p.Clic(p.Buscar("button", "aria-label", "Asiento 1, disponible"));
            await p.Marcar(Casilla(p), true); await p.Clic(p.Boton(Iniciar));
            check(p.Texto.Contains("antes de reintentar. Además, no quedan asientos de Lugar1 a Lugar2.") && !p.Texto.Contains("No quedan lugares para este viaje") && !Marcada(p),
                "FIN-048 F2 a full leg is mentioned although another leg has a chosen seat");
        }
    }

    // F3: cerrar y reabrir borra la casilla previa al pago.
    public static async Task F3(Action<bool, string> check)
    {
        await using var api = new ApiFalsa();
        await api.IngresarAsync("pasajero");
        api.Ruta = (k, _) => k switch
        {
            "GET /api/paradas" => R(200, "[]"),
            "GET /api/intentos-compra/pendiente" => R(200, "{\"intento\":" + Intento(Parado) + ",\"pago\":null}"),
            Cotizacion => R(200, Cotizado('a', Parado)),
            _ => null
        };
        var p = await api.MontarAsync(typeof(BuscarItinerario));
        await p.Marcar(Casilla(p), true); await p.Clic(p.Boton("Volver a itinerarios")); await p.Clic(p.Boton("Volver a la compra en curso"));
        check(Casilla(p) is not null && !Marcada(p) && p.Boton(Seguir)?.Deshabilitado == true, "FIN-048 F3 closing and reopening clears the box before paying");
    }

    // F4: con otro tramo lleno que el aviso no nombra, primero contesta la API.
    public static async Task F4(Action<bool, string> check)
    {
        var (a, p) = await AbrirAsync(k => k == Plano1 ? R(200, Plano(1, false)) : k == Plano2 ? R(200, Plano(2, false)) : k == Crear ? R(409, Rechazo(1, 2)) : null, Viaje(Solo, ""));
        await using var _ = a;
        await p.Clic(p.Boton(Consultar)); await p.Marcar(Casilla(p), true); await p.Clic(p.Boton(Iniciar));
        check(!Acepta(Cuerpos(a)[0]) && Aviso(p).Contains("Tramo 2") && !Marcada(p), "FIN-048 F4 a full leg left out of the notice is not accepted by it");
        await p.Marcar(Casilla(p), true); await p.Clic(p.Boton(Iniciar));
        check(Acepta(Cuerpos(a)[1]), "FIN-048 F4 naming both legs allows accepting them");
    }

    // F5: los tramos del 409 se acotan como en Mobile: 8192 caracteres, 10 tramos sin repetir y nombres de 1 a 200.
    public static async Task F5(Action<bool, string> check)
    {
        await using var api = new ApiFalsa();
        await api.IngresarAsync("pasajero");
        async Task<int?> Tramos(string cuerpo)
        {
            api.Ruta = (_, _) => R(409, cuerpo);
            return (await api.Sesion.SolicitarAutenticadaAsync(HttpMethod.Post, "/x", null)).TramosParados?.Count;
        }
        string Nombre(int largo) => Rechazo(1).Replace("\"a\"", "\"" + new string('n', largo) + "\"");
        string Largo(int total) => Rechazo(1).Replace("\"m\"", "\"" + new string('m', total - Rechazo(1).Length + 1) + "\"");
        check(await Tramos(Rechazo(Enumerable.Range(1, 10).ToArray())) == 10 && await Tramos(Nombre(200)) == 1 && await Tramos(Largo(8192)) == 1,
            "FIN-048 F5 the limits themselves are accepted");
        foreach (var (caso, cuerpo) in new[] { ("11 legs", Rechazo(Enumerable.Range(1, 11).ToArray())), ("a 201 character name", Nombre(201)), ("an empty name", Nombre(0)),
            ("8193 characters", Largo(8193)), ("a repeated order", Rechazo(1, 1)) })
            check(await Tramos(cuerpo) is null, $"FIN-048 F5 {caso} is an ordinary 409");
    }
}
