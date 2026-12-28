using System.Text.Json;
using Web_App.Components.Pages;
using Web_App.Components.Purchase;
using Web_App.Models.Operational;
using Web_App.Models.Purchase;

// FIN-048-02: aviso y aceptación antes de reservar, «Va parado» y «Completo», sobre los componentes renderizados.
internal static class StandingChecks
{
    private const string Intentos = "POST /api/intentos-compra";
    private const string Plano = "GET /api/servicios/SV-01/asientos";
    private const string Cotizacion = "GET /api/intentos-compra/IC-48/cotizacion";
    private const string Casilla = "Acepto viajar parado en los tramos indicados.";
    private const string Libre = """{"servicioId":"SV-01","salidaId":"SA-01","asientos":[{"numero":1,"disponible":true},{"numero":2,"disponible":false}]}""";
    private const string Lleno = """{"servicioId":"SV-01","salidaId":"SA-01","asientos":[{"numero":1,"disponible":false},{"numero":2,"disponible":false}]}""";
    private const string Rechazo = """{"codigo":"requiereViajarParado","mensaje":"No quedan asientos de Ombúes a Colonia: se viaja parado. Para continuar hay que aceptarlo.","tramos":[{"orden":1,"servicioId":"SV-01","origenNombre":"Ombúes","destinoNombre":"Colonia"}]}""";
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    { Converters = { new System.Text.Json.Serialization.JsonStringEnumConverter(JsonNamingPolicy.CamelCase) } };

    private static string Viaje(string extra = "", string politica = "asignacionAutomatica") =>
        $$"""{"salida":"2026-11-18T09:00:00","llegada":"2026-11-18T10:00:00","precioTotal":125,"transbordo":null,"tramos":[{"orden":1,"servicioId":"SV-01","tramoId":"TR-01","origen":{"id":"P1","nombre":"Ombúes"},"destino":{"id":"P2","nombre":"Colonia"},"importe":125,"politicaAsiento":"{{politica}}"{{extra}}}]}""";
    private static string Intento(bool parado) =>
        $$"""{"intentoId":"IC-48","itinerario":{{Viaje(parado ? ",\"parado\":true" : "")}},"holdVenceEn":"2099-11-18T09:15:00Z"}""";
    private static string Cotizado(bool parado) =>
        $$"""{"intentoId":"IC-48","cotizacionOriginal":{{Viaje()}},"cotizacionActual":{{Viaje(parado ? ",\"parado\":true" : "")}},"cambioPrecio":false,"huellaCotizacion":"{{new string('a', 64)}}","holdVenceEn":"2099-11-18T09:15:00Z"}""";
    private static string SoloParados() => Viaje(",\"disponibilidad\":\"soloParados\"");
    private static Task<(int, string)> R(int status, string body) => Task.FromResult((status, body));

    private static async Task<(ApiFalsa Api, Pantalla Pantalla)> AbrirAsync(Func<string, string?, Task<(int, string)>?> ruta,
        string? viaje = null, IntentoPendienteResponseDto? pendiente = null)
    {
        var api = new ApiFalsa();
        await api.IngresarAsync("pasajero");
        api.Ruta = ruta;
        var itinerario = pendiente?.Intento.Itinerario ?? JsonSerializer.Deserialize<ItinerarioDto>(viaje ?? Viaje(), Json)!;
        var parametros = new Dictionary<string, object?> { ["Itinerario"] = itinerario, ["IntentoPendiente"] = pendiente };
        return (api, await api.MontarAsync(typeof(CompraItinerario), parametros));
    }

    private static Nodo? Check(Pantalla p) => p.Buscar("input", "type", "checkbox");
    private static JsonElement Cuerpo(ApiFalsa api, int indice) =>
        JsonDocument.Parse(api.Pedidos.Where(p => p.Clave == Intentos).ElementAt(indice).Cuerpo!).RootElement;

    public static async Task RunAsync(Action<bool, string> check)
    {
        await Busqueda(check);
        await PlanoLleno(check);
        await LlenoSinAviso(check);
        await RechazoAlReservar(check);
        await DosTramos(check);
        await SegundaAceptacion(check);
        await RetomadaSinPago(check);
        await AsientoLiberadoYOtraVezLleno(check);
        await ReintentoAmbiguo(check);
        await Sentados(check);
        await Retomar(check);
    }

    private static async Task Busqueda(Action<bool, string> check)
    {
        await using var api = new ApiFalsa();
        await api.IngresarAsync("pasajero");
        var lista = "[" + Viaje() + "," + Viaje(",\"disponibilidad\":\"soloParados\"") + "," + Viaje(",\"disponibilidad\":\"completo\"") + "]";
        api.Ruta = (clave, _) => clave switch
        {
            "GET /api/paradas" => R(200, """[{"id":"P1","nombre":"Ombúes"},{"id":"P2","nombre":"Colonia"}]"""),
            "GET /api/intentos-compra/pendiente" => R(204, ""),
            "GET /api/itinerarios" => R(200, lista),
            _ => null
        };
        var pantalla = await api.MontarAsync(typeof(BuscarItinerario));
        await pantalla.Cambiar(pantalla.Buscar("select", "id", "origen"), "P1");
        await pantalla.Cambiar(pantalla.Buscar("select", "id", "destino"), "P2");
        await pantalla.Enviar(pantalla.Arbol().Todos().First(n => n.Etiqueta == "form"));
        var tarjetas = pantalla.Arbol().Todos().Where(n => n.Etiqueta == "article").ToList();
        check(tarjetas.Count == 3, "FIN-048 search renders the three results");
        if (tarjetas.Count != 3) return;
        bool Compra(Nodo n) => n.Todos().Any(b => b.Etiqueta == "button" && b.TextoCompleto() == "Comprar este viaje");
        var sentado = tarjetas[0].TextoCompleto();
        check(Compra(tarjetas[0]) && sentado.Contains("Asiento: asignación automática") && !sentado.Contains("parado") && !sentado.Contains("Completo"),
            "FIN-048 a trip with seats looks as before");
        check(Compra(tarjetas[1]) && tarjetas[1].TextoCompleto().Contains("No hay asientos disponibles de Ombúes a Colonia: te toca ir parado."),
            "FIN-048 a standing-only trip says so before starting");
        check(!Compra(tarjetas[2]) && tarjetas[2].TextoCompleto().Contains("Completo")
            && tarjetas[2].TextoCompleto().Contains("No quedan asientos ni lugares parados de Ombúes a Colonia."),
            "FIN-048 a full trip is shown as Completo and cannot be bought");
        await pantalla.Clic(tarjetas[1].Todos().First(b => b.Etiqueta == "button"));
        check(pantalla.Texto.Contains("No hay asientos disponibles de Ombúes a Colonia: te toca ir parado. Antes de reservar vas a tener que aceptarlo.")
            && api.Cantidad(Intentos) == 0, "FIN-048 the purchase repeats the warning and reserves nothing");
    }

    private static async Task PlanoLleno(Action<bool, string> check)
    {
        var (api, p) = await AbrirAsync((clave, _) => clave switch
        {
            Plano => R(200, Lleno),
            Intentos => R(201, Intento(true)),
            Cotizacion => R(200, Cotizado(true)),
            "POST /api/intentos-compra/IC-48/pagos/sincronizar" => R(200, """{"pago":{"pagoId":"PG-48","intentoId":"IC-48","estado":"aprobado","importe":125,"moneda":"UYU","holdVenceEn":"2099-11-18T09:15:00Z"},"compra":{"compraId":"CO-48","intentoId":"IC-48","pagoId":"PG-48","confirmadoUtc":"2026-11-18T09:02:00Z","importeTotal":125,"tickets":[{"ticketId":"TI-48","orden":1,"servicioId":"SV-01","tramoId":"TR-01","origenNombre":"Ombúes","destinoNombre":"Colonia","politicaAsiento":"asignacionAutomatica","numeroAsiento":null,"parado":true,"qrOpaco":"opaco"}]}}"""),
            "POST /api/intentos-compra/IC-48/pagos" => R(200, """{"pagoId":"PG-48","intentoId":"IC-48","estado":"pendiente","importe":125,"moneda":"UYU","holdVenceEn":"2099-11-18T09:15:00Z"}"""),
            _ => null
        }, SoloParados());
        await using var _ = api;
        await p.Clic(p.Boton("Consultar asientos"));
        check(p.Texto.Contains("Te toca ir parado") && p.Texto.Contains("Tramo 1: Ombúes a Colonia") && p.Texto.Contains(Casilla),
            "FIN-048 a full seat map names the standing leg and asks for acceptance");
        check(!p.Texto.Contains("El servidor asignará el asiento"), "FIN-048 a full leg does not promise an automatic seat");
        check(Check(p)?.Valor("checked") is null or "False" && p.Boton("Iniciar compra")?.Deshabilitado == true, "FIN-048 the acceptance starts unchecked and blocks the reservation");
        await p.Clic(p.Boton("Iniciar compra"));
        check(api.Cantidad(Intentos) == 0, "FIN-048 refusing reserves nothing");
        await p.Marcar(Check(p), true);
        check(p.Boton("Iniciar compra")?.Deshabilitado == false, "FIN-048 accepting enables the reservation");
        await p.Marcar(Check(p), false);
        await p.Clic(p.Boton("Iniciar compra"));
        check(api.Cantidad(Intentos) == 0, "FIN-048 withdrawing the acceptance reserves nothing");
        await p.Marcar(Check(p), true);
        await p.Clic(p.Boton("Iniciar compra"));
        check(api.Cantidad(Intentos) == 1 && Cuerpo(api, 0).GetProperty("aceptaParados").GetBoolean(), "FIN-048 the accepted purchase sends aceptaParados");
        check(p.Texto.Contains("· Va parado Total actual") && !p.Texto.Contains("asiento automático"), "FIN-048 the purchase summary says Va parado instead of the seat");
        check(Check(p) is null && !p.Texto.Contains("vas sentado"), "FIN-048 the acceptance is not asked again once reserved");
        await p.Clic(p.Boton("Acepto el precio y continuar"));
        await p.Clic(p.Boton("Verificar pago"));
        check(p.Texto.Contains("ticket TI-48 · Va parado") && !p.Texto.Contains("sin asiento"), "FIN-048 the confirmation says Va parado");
    }

    private static async Task RechazoAlReservar(Action<bool, string> check)
    {
        var lecturas = 0;
        var envios = 0;
        TaskCompletionSource<(int, string)>? demora = null;
        var (api, p) = await AbrirAsync((clave, _) => clave switch
        {
            Plano => R(200, lecturas++ == 0 ? Libre : Lleno),
            Intentos => ++envios == 1 ? R(409, Rechazo) : (demora = new()).Task,
            Cotizacion => R(200, Cotizado(false)),
            _ => null
        });
        await using var _ = api;
        await p.Clic(p.Boton("Consultar asientos"));
        check(Check(p) is null && !p.Texto.Contains("parado"), "FIN-048 a free seat asks for nothing");
        await p.Clic(p.Boton("Iniciar compra"));
        check(api.Cantidad(Intentos) == 1 && !Cuerpo(api, 0).TryGetProperty("aceptaParados", out var sin), "FIN-048 the last seat going away reserves nothing as standing");
        check(p.Texto.Contains("Te toca ir parado") && p.Texto.Contains("Tramo 1: Ombúes a Colonia")
            && p.Texto.Contains("Todavía no reservamos ni cobramos nada."), "FIN-048 the 409 shows the notice with the leg");
        check(Check(p) is not null && p.Boton("Iniciar compra")?.Deshabilitado == true && !p.Texto.Contains("La selección ya no está disponible"),
            "FIN-048 the 409 asks for acceptance instead of the generic message");
        await p.Marcar(Check(p), true);
        var primero = p.Clic(p.Boton("Iniciar compra"));
        var segundo = p.Clic(p.Boton("Iniciar compra"));
        check(api.Cantidad(Intentos) == 2, "FIN-048 a double click sends one reservation");
        demora?.SetResult((201, Intento(false)));
        await primero;
        await segundo;
        if (api.Cantidad(Intentos) < 2) return;
        check(Cuerpo(api, 1).GetProperty("aceptaParados").GetBoolean()
            && Cuerpo(api, 1).GetProperty("claveCreacion").GetGuid() != Cuerpo(api, 0).GetProperty("claveCreacion").GetGuid(),
            "FIN-048 the new acceptance uses a new creation key");
        check(p.Texto.Contains("Se liberó un asiento de Ombúes a Colonia: vas sentado. El número figura en el ticket.") && !p.Texto.Contains("Va parado"),
            "FIN-048 a seat assigned after accepting is shown as seated");
    }

    // Plano lleno sin que la búsqueda lo dijera: no se promete ir parado (el máximo puede ser 0); decide la API.
    private static async Task LlenoSinAviso(Action<bool, string> check)
    {
        foreach (var hayParados in new[] { true, false })
        {
            var (api, p) = await AbrirAsync((clave, _) => clave switch
            {
                Plano => R(200, Lleno),
                Intentos => R(409, hayParados ? Rechazo : "\"No hay asientos disponibles para el tramo seleccionado.\""),
                _ => null
            });
            await using var _ = api;
            await p.Clic(p.Boton("Consultar asientos"));
            check(p.Texto.Contains("No quedan asientos en el tramo 1: Ombúes a Colonia.") && !p.Texto.Contains("parado") && Check(p) is null
                && !p.Texto.Contains("El servidor asignará el asiento") && p.Boton("Iniciar compra")?.Deshabilitado == false,
                "FIN-048 a full map alone only says that no seats remain");
            await p.Clic(p.Boton("Iniciar compra"));
            check(api.Cantidad(Intentos) == 1 && !Cuerpo(api, 0).TryGetProperty("aceptaParados", out var sin),
                "FIN-048 the first request never accepts standing");
            if (hayParados)
                check(p.Texto.Contains("Te toca ir parado") && p.Texto.Contains("Tramo 1: Ombúes a Colonia") && p.Boton("Iniciar compra")?.Deshabilitado == true,
                    "FIN-048 requiereViajarParado shows the notice and asks for acceptance");
            else
                check(p.Texto.Contains("No quedan lugares para este viaje: no se reservó nada. Volvé a los itinerarios y elegí otro.")
                    && !p.Texto.Contains("parado") && Check(p) is null, "FIN-048 the other 409 means no places left");
        }

        // La búsqueda dijo soloParados pero ya no queda lugar: el aviso no se repite.
        var (otra, q) = await AbrirAsync((clave, _) => clave switch
        {
            Plano => R(200, Lleno),
            Intentos => R(409, "\"No hay asientos disponibles para el tramo seleccionado.\""),
            _ => null
        }, SoloParados());
        await using var __ = otra;
        await q.Clic(q.Boton("Consultar asientos"));
        await q.Marcar(Check(q), true);
        await q.Clic(q.Boton("Iniciar compra"));
        check(q.Texto.Contains("No quedan lugares para este viaje") && Check(q) is null && !q.Texto.Contains("Te toca ir parado"),
            "FIN-048 a stale standing-only search is not repeated after the refusal");
    }

    // El asiento elegido en otro tramo también se ocupó: ese tramo pasa al aviso y no queda bloqueado.
    private static async Task DosTramos(Action<bool, string> check)
    {
        var rechazo = Rechazo.Replace("}]}", "},{\"orden\":2,\"servicioId\":\"SV-02\",\"origenNombre\":\"Colonia\",\"destinoNombre\":\"Carmelo\"}]}");
        var viaje = Viaje().Replace("}]}", "},{\"orden\":2,\"servicioId\":\"SV-02\",\"origen\":{\"id\":\"P2\",\"nombre\":\"Colonia\"},\"destino\":{\"id\":\"P3\",\"nombre\":\"Carmelo\"},\"politicaAsiento\":\"asignacionAutomatica\"}]}");
        var lecturas = 0;
        var envios = 0;
        var (api, p) = await AbrirAsync((clave, _) => clave switch
        {
            Plano => R(200, lecturas == 0 ? Libre : Lleno),
            "GET /api/servicios/SV-02/asientos" => R(200, (lecturas++ == 0 ? Libre : Lleno).Replace("SV-01", "SV-02")),
            Intentos => ++envios == 1 ? R(409, rechazo) : R(503, ""),
            _ => null
        }, viaje);
        await using var _ = api;
        await p.Clic(p.Boton("Consultar asientos"));
        await p.Clic(p.Arbol().Todos().Last(n => n.Valor("aria-label") == "Asiento 1, disponible"));
        await p.Clic(p.Boton("Iniciar compra"));
        check(p.Texto.Contains("Tramo 1: Ombúes a Colonia") && p.Texto.Contains("Tramo 2: Colonia a Carmelo"),
            "FIN-048 the notice names each standing leg");
        await p.Marcar(Check(p), true);
        await p.Clic(p.Boton("Iniciar compra"));
        check(api.Cantidad(Intentos) == 2 && Cuerpo(api, 1).GetProperty("aceptaParados").GetBoolean()
            && Cuerpo(api, 1).GetProperty("tramos")[1].GetProperty("numeroAsiento").ValueKind == JsonValueKind.Null,
            "FIN-048 a chosen seat that is gone does not block the standing purchase");
    }

    // La aceptación vale para toda la compra: la API puede reservar parado un tramo que el aviso no nombró.
    private static async Task SegundaAceptacion(Action<bool, string> check)
    {
        const string Pagar = "POST /api/intentos-compra/IC-48/pagos";
        const string Seguir = "Acepto el precio y continuar";
        string Dos(string extra1, string extra2) => Viaje(extra1).Replace("}]}", "},{\"orden\":2,\"servicioId\":\"SV-02\",\"origen\":{\"id\":\"P2\",\"nombre\":\"Colonia\"},\"destino\":{\"id\":\"P3\",\"nombre\":\"Carmelo\"},\"politicaAsiento\":\"asignacionAutomatica\"" + extra2 + "}]}");
        const string Parado = ",\"parado\":true";
        string IntentoDos() => "{\"intentoId\":\"IC-48\",\"itinerario\":" + Dos(Parado, Parado) + ",\"holdVenceEn\":\"2099-11-18T09:15:00Z\"}";
        string CotizadoDos(int precio) => "{\"intentoId\":\"IC-48\",\"cotizacionOriginal\":" + Dos("", "") + ",\"cotizacionActual\":" + Dos(Parado, Parado).Replace("\"precioTotal\":125", "\"precioTotal\":" + precio)
            + ",\"cambioPrecio\":false,\"huellaCotizacion\":\"" + new string('a', 64) + "\",\"holdVenceEn\":\"2099-11-18T09:15:00Z\"}";
        var cotizaciones = 0;
        var pagos = 0;
        var (api, p) = await AbrirAsync((clave, _) => clave switch
        {
            Plano => R(200, Lleno),
            "GET /api/servicios/SV-02/asientos" => R(200, Libre.Replace("SV-01", "SV-02")),
            Intentos => R(201, IntentoDos()),
            Cotizacion => R(200, CotizadoDos(cotizaciones++ == 0 ? 125 : 130)),
            Pagar => ++pagos == 1 ? R(409, "\"El precio cambió.\"") : R(200, """{"pagoId":"PG-48","intentoId":"IC-48","estado":"pendiente","importe":130,"moneda":"UYU","holdVenceEn":"2099-11-18T09:15:00Z"}"""),
            _ => null
        }, Dos(",\"disponibilidad\":\"soloParados\"", ""));
        await using var _ = api;
        await p.Clic(p.Boton("Consultar asientos"));
        await p.Marcar(Check(p), true);
        await p.Clic(p.Boton("Iniciar compra"));
        var aviso = p.Arbol().Todos().FirstOrDefault(n => n.Etiqueta == "fieldset" && n.Valor("class") == "aviso-parados")?.TextoCompleto() ?? "";
        check(aviso.Contains("Tramo 2: Colonia a Carmelo") && !aviso.Contains("Tramo 1") && aviso.Contains(Casilla),
            "FIN-048 a standing leg the notice never named is named before paying, and only that one");
        check(Check(p)?.Valor("checked") is null or "False" && p.Boton(Seguir)?.Deshabilitado == true && p.Boton("Cancelar compra")?.Deshabilitado == false,
            "FIN-048 paying waits for the new acceptance and the purchase stays cancellable");
        // Este renderizador dispara el evento aunque el botón esté deshabilitado: prueba el manejador, no el botón.
        await p.Clic(p.Boton(Seguir));
        check(api.Cantidad(Pagar) == 0, "FIN-048 the payment handler itself refuses a missing acceptance");
        await p.Marcar(Check(p), true);
        check(p.Boton(Seguir)?.Deshabilitado == false, "FIN-048 the new acceptance enables paying");
        await p.Clic(p.Boton(Seguir));
        check(api.Cantidad(Pagar) == 1 && p.Texto.Contains("El precio cambió") && Check(p) is null && p.Boton(Seguir)?.Deshabilitado == false,
            "FIN-048 a price change does not ask again for accepted legs");

        // Sin aviso previo: el tramo llega parado solo en la cotización.
        var (otra, q) = await AbrirAsync((clave, _) => clave switch
        {
            Plano => R(200, Libre),
            Intentos => R(201, Intento(false)),
            Cotizacion => R(200, Cotizado(true)),
            "POST /api/intentos-compra/IC-48/cancelacion" => R(204, ""),
            _ => null
        });
        await using var __ = otra;
        await q.Clic(q.Boton("Consultar asientos"));
        await q.Clic(q.Boton("Iniciar compra"));
        check(q.Texto.Contains("Tramo 1: Ombúes a Colonia") && Check(q) is not null && q.Boton(Seguir)?.Deshabilitado == true,
            "FIN-048 a standing leg only in the quote also needs acceptance");
        await q.Clic(q.Boton("Cancelar compra"));
        await q.Clic(q.Boton("Sí, cancelar compra"));
        check(otra.Cantidad("POST /api/intentos-compra/IC-48/cancelacion") == 1 && otra.Cantidad(Pagar) == 0, "FIN-048 the purchase can be cancelled instead");
    }

    // Retomada sin pago: no se sabe qué se aceptó (la respuesta de la creación pudo perderse), se pide todo.
    private static async Task RetomadaSinPago(Action<bool, string> check)
    {
        const string Pagar = "POST /api/intentos-compra/IC-48/pagos";
        const string Seguir = "Acepto el precio y continuar";
        const string Pendiente = """{"pagoId":"PG-48","intentoId":"IC-48","estado":"pendiente","importe":125,"moneda":"UYU","holdVenceEn":"2099-11-18T09:15:00Z"}""";
        var viaje = Viaje().Replace("}]}", "},{\"orden\":2,\"servicioId\":\"SV-02\",\"origen\":{\"id\":\"P2\",\"nombre\":\"Colonia\"},\"destino\":{\"id\":\"P3\",\"nombre\":\"Carmelo\"},\"politicaAsiento\":\"asignacionAutomatica\"}]}")
            .Replace("\"politicaAsiento\":\"asignacionAutomatica\"", "\"politicaAsiento\":\"asignacionAutomatica\",\"parado\":true");
        var intento = "{\"intentoId\":\"IC-48\",\"itinerario\":" + viaje + ",\"holdVenceEn\":\"2099-11-18T09:15:00Z\"}";
        var cotizado = "{\"intentoId\":\"IC-48\",\"cotizacionOriginal\":" + viaje + ",\"cotizacionActual\":" + viaje
            + ",\"cambioPrecio\":false,\"huellaCotizacion\":\"" + new string('a', 64) + "\",\"holdVenceEn\":\"2099-11-18T09:15:00Z\"}";
        IntentoPendienteResponseDto Retomado(string pago) => JsonSerializer.Deserialize<IntentoPendienteResponseDto>("{\"intento\":" + intento + ",\"pago\":" + pago + "}", Json)!;

        var (api, p) = await AbrirAsync((clave, _) => clave == Cotizacion ? R(200, cotizado) : clave == Pagar ? R(200, Pendiente) : null, pendiente: Retomado("null"));
        await using var _ = api;
        check(p.Texto.Contains("Tramo 1: Ombúes a Colonia") && p.Texto.Contains("Tramo 2: Colonia a Carmelo") && p.Texto.Contains(Casilla)
            && p.Boton(Seguir)?.Deshabilitado == true && p.Boton("Cancelar compra") is not null,
            "FIN-048 a resumed purchase without payment asks for every standing leg");
        await p.Clic(p.Boton(Seguir));
        check(api.Cantidad(Pagar) == 0, "FIN-048 the resumed purchase is not paid without accepting");
        await p.Marcar(Check(p), true);
        await p.Clic(p.Boton(Seguir));
        check(api.Cantidad(Pagar) == 1, "FIN-048 the resumed purchase is paid after accepting");

        // Con un pago anterior rechazado, el pago nuevo también pide aceptar.
        var rechazado = Pendiente.Replace("\"pendiente\"", "\"rechazado\"");
        var (otra, q) = await AbrirAsync((clave, _) => clave == Cotizacion ? R(200, cotizado) : null, pendiente: Retomado(rechazado));
        await using var __ = otra;
        await q.Clic(q.Boton("Revisar cotización para reintentar"));
        check(q.Texto.Contains("Va parado") && Check(q) is not null && q.Boton(Seguir)?.Deshabilitado == true,
            "FIN-048 a resumed purchase asks again before a new payment");
    }

    private static async Task AsientoLiberadoYOtraVezLleno(Action<bool, string> check)
    {
        var lecturas = 0;
        var envios = 0;
        var (api, p) = await AbrirAsync((clave, _) => clave switch
        {
            Plano => R(200, lecturas++ < 2 ? Libre : Lleno),
            Intentos => ++envios == 1 ? R(409, Rechazo) : R(409, "\"El asiento 1 no está disponible para el tramo seleccionado.\""),
            _ => null
        });
        await using var _ = api;
        await p.Clic(p.Boton("Consultar asientos"));
        await p.Clic(p.Boton("Iniciar compra"));
        await p.Marcar(Check(p), true);
        await p.Clic(p.Arbol().Todos().First(n => n.Valor("aria-label") == "Asiento 1, disponible"));
        check(Check(p) is null, "FIN-048 choosing a freed seat drops the standing notice");
        await p.Clic(p.Boton("Iniciar compra"));
        check(api.Cantidad(Intentos) == 2 && !Cuerpo(api, 1).TryGetProperty("aceptaParados", out var sin), "FIN-048 the seated retry accepts nothing");
        check(p.Texto.Contains("Te toca ir parado") && Check(p)?.Valor("checked") is null or "False" && p.Boton("Iniciar compra")?.Deshabilitado == true,
            "FIN-048 the notice comes back unchecked when the map is full again");
    }

    private static async Task ReintentoAmbiguo(Action<bool, string> check)
    {
        var envios = 0;
        var (api, p) = await AbrirAsync((clave, _) => clave switch
        {
            Plano => R(200, Lleno),
            Intentos => ++envios == 1 ? R(503, "") : R(201, Intento(true)),
            Cotizacion => R(200, Cotizado(true)),
            _ => null
        }, SoloParados());
        await using var _ = api;
        await p.Clic(p.Boton("Consultar asientos"));
        await p.Marcar(Check(p), true);
        await p.Clic(p.Boton("Iniciar compra"));
        await p.Clic(p.Boton("Reintentar el mismo intento"));
        check(api.Cantidad(Intentos) == 2 && api.Pedidos.Where(x => x.Clave == Intentos).Select(x => x.Cuerpo).Distinct().Count() == 1
            && Cuerpo(api, 1).GetProperty("aceptaParados").GetBoolean(), "FIN-048 retrying an ambiguous response keeps key and acceptance");

        // Otro viaje: la aceptación no se recuerda.
        var (otra, q) = await AbrirAsync((clave, _) => clave == Plano ? R(200, Lleno) : null, SoloParados());
        await using var __ = otra;
        await q.Clic(q.Boton("Consultar asientos"));
        check(q.Boton("Iniciar compra")?.Deshabilitado == true, "FIN-048 another purchase asks for acceptance again");
    }

    private static async Task Sentados(Action<bool, string> check)
    {
        var (api, p) = await AbrirAsync((clave, _) => clave switch
        {
            Plano => R(200, Libre),
            Intentos => R(201, Intento(false)),
            Cotizacion => R(200, Cotizado(false)),
            _ => null
        });
        await using var _ = api;
        await p.Clic(p.Boton("Consultar asientos"));
        await p.Clic(p.Boton("Iniciar compra"));
        var cuerpo = api.Pedidos.Single(x => x.Clave == Intentos).Cuerpo!;
        check(!cuerpo.Contains("aceptaParados") && cuerpo.EndsWith("\"tramos\":[{\"orden\":1,\"servicioId\":\"SV-01\",\"numeroAsiento\":null}]}"),
            "FIN-048 a seated purchase sends the same request as before");
        check(p.Texto.Contains("· asiento automático") && !p.Texto.Contains("parado"), "FIN-048 the seated summary is unchanged");

        // Un 409 distinto conserva su mensaje.
        var (otra, q) = await AbrirAsync((clave, _) => clave switch
        {
            Plano => R(200, Libre),
            Intentos => R(409, "\"El asiento 1 no está disponible para el tramo seleccionado.\""),
            _ => null
        });
        await using var __ = otra;
        await q.Clic(q.Boton("Consultar asientos"));
        await q.Clic(q.Boton("Iniciar compra"));
        check(q.Texto.Contains("La disponibilidad cambió. Volvé a elegir o confirmá la asignación automática antes de reintentar.")
            && !q.Texto.Contains("parado") && Check(q) is null, "FIN-048 another 409 keeps its message");
    }

    private static async Task Retomar(Action<bool, string> check)
    {
        var pendiente = JsonSerializer.Deserialize<IntentoPendienteResponseDto>(
            "{\"intento\":" + Intento(true) + ",\"pago\":{\"pagoId\":\"PG-48\",\"intentoId\":\"IC-48\",\"estado\":\"pendiente\",\"importe\":125,\"moneda\":\"UYU\",\"holdVenceEn\":\"2099-11-18T09:15:00Z\"}}", Json)!;
        var (api, p) = await AbrirAsync((clave, _) => clave == "POST /api/intentos-compra/IC-48/pagos/sincronizar"
            ? R(200, """{"pago":{"pagoId":"PG-48","intentoId":"IC-48","estado":"pendiente","importe":125,"moneda":"UYU","holdVenceEn":"2099-11-18T09:15:00Z"},"compra":null}""") : null, pendiente: pendiente);
        await using var _ = api;
        check(p.Texto.Contains("Tramo 1: Ombúes a Colonia · Va parado") && Check(p) is null, "FIN-048 a resumed pending purchase shows the standing leg");
    }
}
