// FIN-045-03: venta de mostrador en la Web, sobre los componentes renderizados.
using System.Text.Json;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Web_App.Components.Layout;
using Web_App.Components.Pages.Vendedor;
using Web_App.Services.Abonos;
using Web_App.Services.Operational;

var total = 0;
var fallas = 0;
void Check(bool condicion, string nombre)
{
    total++;
    if (condicion) return;
    fallas++;
    Console.Error.WriteLine("FAIL " + nombre);
}

foreach (var caso in new Func<Action<bool, string>, Task>[]
{
    Casos.Acceso, Casos.VentaSentada, Casos.DatosOpcionalesYNuevaVenta, Casos.AsientoElegido, Casos.Parado, Casos.PlanoLlenoSinAviso,
    Casos.DosTramos, Casos.ImporteCambiado, Casos.RespuestaPerdida, Casos.SesionVencida, Casos.DobleClic, Casos.ContenidoNuevoClaveNueva,
    Casos.Rechazos, Casos.Reimpresion, Casos.ConcurrenteTrasRespuestaPerdida, Casos.EstadosAjenosTrasRespuestaPerdida,
    Casos.AvisoAlSalir, Casos.RechazoEnOtraPagina, Casos.UnSoloEnvio
})
{
    try { await caso(Check); }
    catch (Exception e) { Check(false, $"{caso.Method.Name} threw {e.GetType().Name}: {e.Message}"); }
}

Console.WriteLine($"{total - fallas}/{total} Web counter checks passed.");
return fallas == 0 ? 0 : 1;

static class Casos
{
    const string Ventas = "POST /api/mostrador/ventas";
    const string Plano1 = "GET /api/servicios/SV-01/asientos";
    const string Plano2 = "GET /api/servicios/SV-02/asientos";
    const string Casilla = "Ya le avisé que va parado y acepta.";
    const string Libre1 = """{"servicioId":"SV-01","salidaId":"SA-01","asientos":[{"numero":1,"disponible":false},{"numero":2,"disponible":true},{"numero":3,"disponible":true}]}""";
    const string Libre2 = """{"servicioId":"SV-02","salidaId":"SA-02","asientos":[{"numero":1,"disponible":false},{"numero":4,"disponible":true}]}""";
    const string Lleno1 = """{"servicioId":"SV-01","salidaId":"SA-01","asientos":[{"numero":1,"disponible":false},{"numero":2,"disponible":false}]}""";
    static readonly string Qr1 = new('a', 64), Qr2 = new('b', 64);

    static Task<(int, string)> R(int status, string body) => Task.FromResult((status, body));
    static string Tramo(int orden, string de, string a, string extra = "") =>
        $$"""{"orden":{{orden}},"servicioId":"SV-0{{orden}}","tramoId":"TR-0{{orden}}","origen":{"id":"P{{orden}}","nombre":"{{de}}"},"destino":{"id":"P{{orden + 1}}","nombre":"{{a}}"},"salida":"2027-01-05T{{8 + orden:00}}:00:00","llegada":"2027-01-05T{{8 + orden:00}}:45:00","importe":300,"politicaAsiento":"asignacionAutomatica"{{extra}}}""";
    static string Viajes(string extra = "") =>
        $$"""[{"salida":"2027-01-05T09:00:00","llegada":"2027-01-05T09:45:00","precioTotal":300,"transbordo":null,"tramos":[{{Tramo(1, "Ombúes", "Colonia", extra)}}]}]""";
    static string DosViajes(string extra = "") =>
        $$"""[{"salida":"2027-01-05T09:00:00","llegada":"2027-01-05T10:45:00","precioTotal":600,"transbordo":{"parada":{"id":"P2","nombre":"Colonia"},"minutos":15},"tramos":[{{Tramo(1, "Ombúes", "Colonia", extra)}},{{Tramo(2, "Colonia", "Carmelo")}}]}]""";
    const string Parados = ",\"disponibilidad\":\"soloParados\"";
    static string Ticket(int orden, string de, string a, int? asiento, bool parado, decimal importe = 300) =>
        $$"""{"ticketId":"TI-2{{orden}}","orden":{{orden}},"servicioId":"SV-0{{orden}}","tramoId":"TR-0{{orden}}","origenNombre":"{{de}}","destinoNombre":"{{a}}","salida":"2027-01-05T{{8 + orden:00}}:00:00","llegada":"2027-01-05T{{8 + orden:00}}:45:00","importe":{{importe}},"politicaAsiento":"asignacionAutomatica","numeroAsiento":{{(asiento?.ToString() ?? "null")}}{{(parado ? ",\"parado\":true" : "")}},"qrOpaco":"{{(orden == 1 ? Qr1 : Qr2)}}"}""";
    static string Venta(string tickets, decimal importe = 300, string extra = "") =>
        $$"""{"ventaId":"CO-12","confirmadoUtc":"2027-01-01T15:00:00Z","importeTotal":{{importe}},"moneda":"UYU","medioPago":"efectivo","agencia":{"id":"AG-1","nombre":"Terminal Colonia"},"tickets":[{{tickets}}]{{extra}}}""";
    static readonly string Sentada = Venta(Ticket(1, "Ombúes", "Colonia", 2, false));
    static string RechazoParados(int orden = 1) =>
        $$"""{"codigo":"requiereViajarParado","mensaje":"No quedan asientos de Ombúes a Colonia: se viaja parado.","tramos":[{"orden":{{orden}},"servicioId":"SV-0{{orden}}","origenNombre":"Ombúes","destinoNombre":"Colonia"}]}""";
    static string Codigo(string codigo, string mensaje = "Mensaje de la API.") => $$"""{"codigo":"{{codigo}}","mensaje":"{{mensaje}}"}""";

    sealed class Mostrador_(ApiFalsa api, Pantalla p) : IAsyncDisposable
    {
        public ApiFalsa Api = api;
        public Pantalla P = p;
        public ValueTask DisposeAsync() => Api.DisposeAsync();
    }

    // Venta por defecto y planos libres; cada caso pisa lo que necesita con «ruta».
    static async Task<Mostrador_> AbrirAsync(Func<string, string?, Task<(int, string)>?>? ruta = null, string? viajes = null, string rol = "vendedor")
    {
        var api = new ApiFalsa();
        await api.IngresarAsync(rol);
        api.Ruta = (clave, cuerpo) => ruta?.Invoke(clave, cuerpo) ?? clave switch
        {
            "GET /api/mostrador/agencia" => R(200, """{"id":"AG-1","nombre":"Terminal Colonia"}"""),
            "GET /api/paradas" => R(200, """[{"id":"P1","nombre":"Ombúes"},{"id":"P2","nombre":"Colonia"},{"id":"P3","nombre":"Carmelo"}]"""),
            "GET /api/itinerarios" => R(200, viajes ?? Viajes()),
            Plano1 => R(200, Libre1),
            Plano2 => R(200, Libre2),
            Ventas => R(201, Sentada),
            _ => null
        };
        return new(api, await api.MontarAsync(typeof(Mostrador)));
    }

    static async Task BuscarAsync(Pantalla p)
    {
        await p.Cambiar(p.Buscar("select", "id", "venta-origen"), "P1");
        await p.Cambiar(p.Buscar("select", "id", "venta-destino"), "P2");
        await p.Enviar(p.Arbol().Todos().FirstOrDefault(n => n.Etiqueta == "form"));
    }

    static Nodo? Elegir(Pantalla p) => p.Buscar("button", "aria-label", "Elegir el viaje de las 09:00");
    static async Task ElegirAsync(Pantalla p) { await BuscarAsync(p); await p.Clic(Elegir(p)); }
    static Nodo? Confirmar(Pantalla p, string importe = "$ 300,00") => p.Boton($"Cobré {importe} en efectivo, confirmar venta");
    static Nodo? Casillero(Pantalla p) => p.Buscar("input", "type", "checkbox");
    static List<JsonElement> Cuerpos(ApiFalsa api) =>
        api.Pedidos.Where(x => x.Clave == Ventas).Select(x => JsonDocument.Parse(x.Cuerpo!).RootElement).ToList();
    static Guid Clave(JsonElement cuerpo) => cuerpo.GetProperty("claveVenta").GetGuid();
    static bool Acepta(JsonElement cuerpo) => cuerpo.TryGetProperty("aceptaParados", out var v) && v.GetBoolean();
    static List<Nodo> Tickets(Pantalla p) => p.Arbol().Todos().Where(n => n.Valor("class")?.Split(' ').Contains("ticket") == true).ToList();

    public static async Task Acceso(Action<bool, string> check)
    {
        foreach (var rol in new string?[] { null, "pasajero", "cobrador" })
        {
            await using var api = new ApiFalsa();
            if (rol is not null) await api.IngresarAsync(rol);
            var p = await api.MontarAsync(typeof(Mostrador));
            check(api.Pedidos.Count == 0 && p.Buscar("select", "id", "venta-origen") is null && p.Buscar("input", "id", "numero-venta") is null,
                $"counter page offers nothing and calls nothing for {rol ?? "anonymous"}");
        }
        await using var admin = await AbrirAsync(rol: "administrador");
        check(admin.P.Buscar("input", "id", "numero-venta") is not null && admin.P.Buscar("select", "id", "venta-origen") is null
            && admin.P.Boton("Vender") is null && admin.Api.Pedidos.Count == 0, "administrator can only open sales, never sell");
        await using var v = await AbrirAsync();
        check(v.P.Texto.Contains("Terminal Colonia") && v.P.Buscar("select", "id", "venta-origen") is not null
            && v.P.ContieneMarcado("for=\"venta-origen\"") && v.P.Buscar("input", "id", "venta-fecha") is not null,
            "seller sees the agency and the search form");
    }

    public static async Task VentaSentada(Action<bool, string> check)
    {
        await using var m = await AbrirAsync();
        var p = m.P;
        await ElegirAsync(p);
        check(p.Texto.Contains("Total a cobrar: $ 300,00") && m.Api.Cantidad(Plano1) == 1 && m.Api.Cantidad(Ventas) == 0 && Casillero(p) is null,
            "choosing a trip loads its seats and shows the server's total without selling");
        await p.Clic(Confirmar(p));
        var cuerpo = Cuerpos(m.Api).Single();
        check(cuerpo.EnumerateObject().Select(x => x.Name).Order().SequenceEqual(new[] { "claveVenta", "importeEsperado", "tramos" })
            && Clave(cuerpo) != Guid.Empty && cuerpo.GetProperty("importeEsperado").GetDecimal() == 300m
            && cuerpo.GetProperty("tramos").GetRawText() == """[{"orden":1,"servicioId":"SV-01","numeroAsiento":null}]""",
            "a plain cash sale sends key, selection and expected amount only");
        var tickets = Tickets(p);
        check(tickets.Count == 1 && p.Texto.Contains("Venta CO-12 registrada. Cobrado: $ 300,00."), "the confirmed sale shows one ticket per leg");
        var t = tickets.FirstOrDefault()?.TextoCompleto() ?? "";
        foreach (var dato in new[] { "Terminal Colonia", "Ombúes a Colonia", "05/01/2027", "09:00", "Asiento 2", "$ 300,00", "TI-21", "CO-12", "No es un comprobante fiscal" })
            check(t.Contains(dato), "the ticket shows " + dato);
        check(!t.Contains("Va parado"), "a seated ticket does not say Va parado");
        var camino = tickets.FirstOrDefault()?.Todos().FirstOrDefault(n => n.Etiqueta == "path")?.Valor("d");
        check(camino == CodigoQr.Codificar(Qr1).CaminoSvg(), "the ticket draws the QR of the issued code");
        await p.Clic(p.Boton("Imprimir tickets"));
        check(m.Api.Llamadas.Contains("print"), "printing uses the browser");
        check(Confirmar(p) is null && p.Buscar("select", "id", "venta-origen") is null, "after selling there is nothing left to confirm");
    }

    public static async Task DatosOpcionalesYNuevaVenta(Action<bool, string> check)
    {
        await using var m = await AbrirAsync();
        var p = m.P;
        await ElegirAsync(p);
        await p.Cambiar(p.Buscar("input", "id", "venta-nombre"), "  Ana Prueba  ");
        await p.Cambiar(p.Buscar("input", "id", "venta-contacto"), "099 000 000");
        check(p.ContieneMarcado("for=\"venta-nombre\"") && p.Buscar("input", "id", "venta-nombre")?.Valor("maxlength") == "100",
            "optional data has a label and the API limit");
        await p.Clic(Confirmar(p));
        var cuerpo = Cuerpos(m.Api).Single();
        check(cuerpo.GetProperty("nombre").GetString() == "Ana Prueba" && cuerpo.GetProperty("contacto").GetString() == "099 000 000", "name and contact are sent trimmed");
        check(!p.Texto.Contains("Ana Prueba") && !p.Texto.Contains("099 000 000"), "name and contact do not stay on the sold screen or the ticket");
        await p.Clic(p.Boton("Nueva venta"));
        check(Tickets(p).Count == 0 && !p.Texto.Contains("CO-12") && p.Buscar("select", "id", "venta-origen")?.Valor("value") is null or ""
            && Elegir(p) is null && !p.Texto.Contains("Total a cobrar"), "«Nueva venta» starts clean");
        await ElegirAsync(p);
        check(p.Buscar("input", "id", "venta-nombre")?.Valor("value") is null or "", "the previous passenger data is gone");
        await p.Clic(Confirmar(p));
        var cuerpos = Cuerpos(m.Api);
        check(cuerpos.Count == 2 && !cuerpos[1].TryGetProperty("nombre", out _) && !cuerpos[1].TryGetProperty("contacto", out _)
            && Clave(cuerpos[0]) != Clave(cuerpos[1]), "another sale uses another key and no old data");
    }

    public static async Task AsientoElegido(Action<bool, string> check)
    {
        await using var m = await AbrirAsync();
        var p = m.P;
        await ElegirAsync(p);
        await p.Clic(p.Buscar("button", "aria-label", "Asiento 3, disponible"));
        await p.Clic(Confirmar(p));
        check(Cuerpos(m.Api).Single().GetProperty("tramos")[0].GetProperty("numeroAsiento").GetInt32() == 3, "the chosen seat is sent");
    }

    public static async Task Parado(Action<bool, string> check)
    {
        var parada = Venta(Ticket(1, "Ombúes", "Colonia", null, true));
        await using var m = await AbrirAsync((c, _) => c switch { Plano1 => R(200, Lleno1), Ventas => R(201, parada), _ => null }, Viajes(Parados));
        var p = m.P;
        await ElegirAsync(p);
        check(p.Texto.Contains("«No hay asientos disponibles, te toca ir parado de Ombúes a Colonia.»") && Casillero(p)?.Valor("checked") != "True",
            "before charging the seller is told what to say");
        check(Confirmar(p)?.Deshabilitado == true, "cannot confirm before telling the passenger");
        await p.Clic(Confirmar(p));
        check(m.Api.Cantidad(Ventas) == 0, "nothing is sold without the confirmation");
        await p.Marcar(Casillero(p), true);
        await p.Clic(Confirmar(p));
        check(m.Api.Cantidad(Ventas) == 1 && Acepta(Cuerpos(m.Api)[0]), "the confirmed notice sends aceptaParados");
        var t = Tickets(p).FirstOrDefault()?.TextoCompleto() ?? "";
        check(t.Contains("Va parado") && !t.Contains("Asiento"), "the standing ticket says Va parado instead of a seat");
        check(!p.Texto.Contains("sin aviso previo"), "an announced standing leg raises no alarm");
        await p.Clic(p.Boton("Nueva venta"));
        await ElegirAsync(p);
        check(Confirmar(p)?.Deshabilitado == true, "acceptance does not survive another sale");

        await using var s = await AbrirAsync((c, _) => c == Plano1 ? R(200, Lleno1) : null, Viajes(Parados));
        await ElegirAsync(s.P);
        await s.P.Marcar(Casillero(s.P), true);
        await s.P.Clic(Confirmar(s.P));
        check(s.P.Texto.Contains("Se liberó un asiento de Ombúes a Colonia: va sentado.") && Tickets(s.P).Count == 1, "an announced standing leg that got a seat is reported");
    }

    public static async Task PlanoLlenoSinAviso(Action<bool, string> check)
    {
        var intentos = 0;
        await using var m = await AbrirAsync((c, _) => c switch
        {
            Plano1 => R(200, Lleno1),
            Ventas => ++intentos == 2 ? R(201, Venta(Ticket(1, "Ombúes", "Colonia", null, true))) : R(409, RechazoParados()),
            _ => null
        });
        var p = m.P;
        await ElegirAsync(p);
        check(Casillero(p) is null && !p.Texto.Contains("parado") && p.Texto.Contains("No quedan asientos en el tramo 1"), "a full map alone does not claim standing room");
        await p.Clic(Confirmar(p));
        check(intentos == 1 && !Acepta(Cuerpos(m.Api)[0]) && Casillero(p) is not null && Tickets(p).Count == 0 && Confirmar(p)?.Deshabilitado == true
            && p.Texto.Contains("No se vendió nada"), "the API rejection asks the seller to tell the passenger");
        check(m.Api.Cantidad(Plano1) == 2, "the map is refreshed after the rejection");
        await p.Marcar(Casillero(p), true);
        await p.Clic(Confirmar(p));
        var cuerpos = Cuerpos(m.Api);
        check(cuerpos.Count == 2 && Acepta(cuerpos[1]) && Clave(cuerpos[0]) != Clave(cuerpos[1]), "accepting sends a new key with aceptaParados");

        // Un rechazo nuevo vuelve a preguntar.
        var veces = 0;
        await using var n = await AbrirAsync((c, _) => c switch { Plano1 => R(200, Lleno1), Ventas => ++veces > 0 ? R(409, RechazoParados()) : null, _ => null }, Viajes(Parados));
        await ElegirAsync(n.P);
        await n.P.Marcar(Casillero(n.P), true);
        await n.P.Clic(Confirmar(n.P));
        check(Casillero(n.P)?.Valor("checked") != "True" && Confirmar(n.P)?.Deshabilitado == true, "a new rejection asks again");
    }

    public static async Task DosTramos(Action<bool, string> check)
    {
        var parada = Venta(Ticket(1, "Ombúes", "Colonia", null, true) + "," + Ticket(2, "Colonia", "Carmelo", 4, false), 600);
        await using var m = await AbrirAsync((c, _) => c switch { Plano1 => R(200, Lleno1), Ventas => R(201, parada), _ => null }, DosViajes(Parados));
        var p = m.P;
        await ElegirAsync(p);
        await p.Marcar(Casillero(p), true);
        await p.Clic(Confirmar(p, "$ 600,00"));
        var tramos = Cuerpos(m.Api).Single().GetProperty("tramos");
        check(tramos[0].GetProperty("numeroAsiento").ValueKind == JsonValueKind.Null && tramos[1].GetProperty("numeroAsiento").GetInt32() == 4,
            "with standing accepted the other leg is pinned to a free seat so it cannot turn standing unannounced");
        check(Tickets(p).Count == 2, "two legs print two tickets");

        var sinAviso = Venta(Ticket(1, "Ombúes", "Colonia", null, true) + "," + Ticket(2, "Colonia", "Carmelo", null, true), 600);
        await using var s = await AbrirAsync((c, _) => c switch { Plano1 => R(200, Lleno1), Ventas => R(201, sinAviso), _ => null }, DosViajes(Parados));
        await ElegirAsync(s.P);
        await s.P.Marcar(Casillero(s.P), true);
        await s.P.Clic(Confirmar(s.P, "$ 600,00"));
        var texto = s.P.Texto;
        check(texto.Contains("sin aviso previo") && texto.Contains("«No hay asientos disponibles, te toca ir parado de Colonia a Carmelo.»")
            && texto.IndexOf("sin aviso previo", StringComparison.Ordinal) < texto.IndexOf("Imprimir tickets", StringComparison.Ordinal),
            "an unannounced standing leg is shown prominently before printing");

        // Otro tramo lleno que el aviso no nombra: primero contesta la API.
        await using var f = await AbrirAsync((c, _) => c switch
        {
            Plano1 => R(200, Lleno1),
            Plano2 => R(200, """{"servicioId":"SV-02","salidaId":"SA-02","asientos":[{"numero":1,"disponible":false}]}"""),
            Ventas => R(409, RechazoParados(2)),
            _ => null
        }, DosViajes(Parados));
        await ElegirAsync(f.P);
        await f.P.Marcar(Casillero(f.P), true);
        await f.P.Clic(Confirmar(f.P, "$ 600,00"));
        check(!Acepta(Cuerpos(f.Api).Single()), "acceptance is not sent while a full leg was never announced");
    }

    public static async Task ImporteCambiado(Action<bool, string> check)
    {
        var intentos = 0;
        await using var m = await AbrirAsync((c, _) => c == Ventas
            ? ++intentos == 1 ? R(409, """{"codigo":"importeCambiado","mensaje":"El importe cambió.","importeActual":350.00}""")
                : R(201, Venta(Ticket(1, "Ombúes", "Colonia", 2, false, 350), 350))
            : null);
        var p = m.P;
        await ElegirAsync(p);
        await p.Clic(Confirmar(p));
        check(p.Texto.Contains("El importe cambió de $ 300,00 a $ 350,00. No se vendió nada.") && m.Api.Cantidad(Ventas) == 1 && Tickets(p).Count == 0,
            "a changed price shows old and new and never retries alone");
        check(Confirmar(p, "$ 350,00")?.Deshabilitado == true && Confirmar(p) is null, "the new amount has to be confirmed again");
        await p.Clic(Confirmar(p, "$ 350,00"));
        check(m.Api.Cantidad(Ventas) == 1, "nothing is sent before confirming the new amount");
        await p.Marcar(Casillero(p), true);
        await p.Clic(Confirmar(p, "$ 350,00"));
        var cuerpos = Cuerpos(m.Api);
        check(cuerpos.Count == 2 && cuerpos[1].GetProperty("importeEsperado").GetDecimal() == 350m && Clave(cuerpos[0]) != Clave(cuerpos[1])
            && Tickets(p).Count == 1, "the confirmed new amount is sent as importeEsperado with a new key");
    }

    public static async Task RespuestaPerdida(Action<bool, string> check)
    {
        foreach (var (nombre, primera) in new (string, Func<Task<(int, string)>>)[]
        {
            ("network error", () => Task.FromException<(int, string)>(new HttpRequestException("x"))),
            ("timeout", () => Task.FromException<(int, string)>(new TaskCanceledException())),
            ("500", () => R(500, "")),
            ("unreadable 201", () => R(201, "no es json")),
            ("201 without tickets", () => R(201, Venta(""))),
            ("ventaConcurrente", () => R(409, Codigo("ventaConcurrente"))),
        })
        {
            var intentos = 0;
            await using var m = await AbrirAsync((c, _) => c == Ventas ? ++intentos == 1 ? primera() : R(200, Sentada) : null);
            var p = m.P;
            await ElegirAsync(p);
            await p.Cambiar(p.Buscar("input", "id", "venta-nombre"), "Ana");
            await p.Clic(Confirmar(p));
            check(Tickets(p).Count == 0 && !p.Texto.Contains("registrada.") && p.Boton("Reintentar la misma venta") is not null, $"{nombre}: nothing is shown as sold");
            check(Confirmar(p) is null && p.Buscar("select", "id", "venta-origen") is null && p.Buscar("input", "id", "venta-nombre") is null
                && p.Boton("Nueva venta") is null && p.Boton("Reimprimir una venta")?.Deshabilitado == true,
                $"{nombre}: no second sale can be started");
            // Volver a la página en el mismo circuito conserva la venta sin confirmar.
            var otra = await m.Api.MontarAsync(typeof(Mostrador));
            check(otra.Boton("Reintentar la misma venta") is not null, $"{nombre}: the pending sale survives leaving the page");
            await otra.Clic(otra.Boton("Reintentar la misma venta"));
            var cuerpos = m.Api.Pedidos.Where(x => x.Clave == Ventas).Select(x => x.Cuerpo).ToList();
            check(cuerpos.Count == 2 && cuerpos[0] == cuerpos[1], $"{nombre}: the retry is the same request with the same key");
            check(Tickets(otra).Count == 1, $"{nombre}: the retry shows the sold ticket");
        }
    }

    public static async Task SesionVencida(Action<bool, string> check)
    {
        var intentos = 0;
        await using var m = await AbrirAsync((c, _) => c == Ventas ? ++intentos switch { 1 => R(500, ""), 2 => R(401, ""), _ => R(200, Sentada) } : null);
        var p = m.P;
        await ElegirAsync(p);
        await p.Clic(Confirmar(p));
        await p.Clic(p.Boton("Reintentar la misma venta"));
        check(!m.Api.Sesion.Estado.Autenticada && p.Texto.Contains("Necesitás ingresar") && p.Texto.Contains("Quedó una venta sin confirmar")
            && Tickets(p).Count == 0 && m.Api.Cantidad(Ventas) == 2, "a 401 asks to sign in, keeps the pending sale and does not loop");
        await m.Api.IngresarAsync("vendedor", new string('B', 42) + "A");
        var ajena = await m.Api.MontarAsync(typeof(Mostrador));
        check(ajena.Boton("Reintentar la misma venta") is null, "another account does not inherit the pending sale");
        await m.Api.SalirAsync();
        await m.Api.IngresarAsync("vendedor");
        var propia = await m.Api.MontarAsync(typeof(Mostrador));
        await propia.Clic(propia.Boton("Reintentar la misma venta"));
        check(Tickets(propia).Count == 1, "the same account can retry after signing in again");

        await using var n = await AbrirAsync((c, _) => c == Ventas ? R(401, "") : null);
        await ElegirAsync(n.P);
        await n.P.Clic(Confirmar(n.P));
        check(n.P.Texto.Contains("Necesitás ingresar") && !n.P.Texto.Contains("Quedó una venta sin confirmar") && Tickets(n.P).Count == 0,
            "a 401 on the first send sold nothing");
    }

    public static async Task DobleClic(Action<bool, string> check)
    {
        var espera = new TaskCompletionSource<(int, string)>();
        await using var m = await AbrirAsync((c, _) => c == Ventas ? espera.Task : null);
        var p = m.P;
        await ElegirAsync(p);
        var boton = Confirmar(p);
        p.Confirmacion = new TaskCompletionSource();
        var primero = p.Clic(boton);
        var segundo = p.Clic(boton);
        check(m.Api.Cantidad(Ventas) == 1, "a double click sends one request");
        p.Confirmacion.SetResult();
        p.Confirmacion = null;
        check(p.Boton("Registrando la venta…")?.Deshabilitado == true, "the button shows it is working");
        espera.SetResult((201, Sentada));
        await primero; await segundo;
        check(m.Api.Cantidad(Ventas) == 1 && Tickets(p).Count == 1, "and shows one sale");

        var lenta = new TaskCompletionSource<(int, string)>();
        var veces = 0;
        await using var r = await AbrirAsync((c, _) => c == Ventas ? ++veces == 1 ? R(500, "") : lenta.Task : null);
        await ElegirAsync(r.P);
        await r.P.Clic(Confirmar(r.P));
        var reintento = r.P.Boton("Reintentar la misma venta");
        var uno = r.P.Clic(reintento);
        var dos = r.P.Clic(reintento);
        check(r.Api.Cantidad(Ventas) == 2, "a double click on retry sends one request");
        lenta.SetResult((200, Sentada));
        await uno; await dos;
    }

    public static async Task ContenidoNuevoClaveNueva(Action<bool, string> check)
    {
        await using var m = await AbrirAsync((c, _) => c == Ventas ? R(400, "\"El nombre admite hasta 100 caracteres.\"") : null);
        var p = m.P;
        await ElegirAsync(p);
        await p.Clic(Confirmar(p));
        check(p.Texto.Contains("El nombre admite hasta 100 caracteres.") && p.Texto.Contains("No se vendió nada") && Tickets(p).Count == 0, "a rejected request shows the API reason");
        await p.Cambiar(p.Buscar("input", "id", "venta-nombre"), "Ana");
        await p.Clic(Confirmar(p));
        await p.Clic(p.Buscar("button", "aria-label", "Asiento 2, disponible"));
        await p.Clic(Confirmar(p));
        var claves = Cuerpos(m.Api).Select(Clave).ToList();
        check(claves.Count == 3 && claves.Distinct().Count() == 3, "every content change uses a new key");
    }

    public static async Task Rechazos(Action<bool, string> check)
    {
        await using (var m = await AbrirAsync((c, _) => c == Ventas ? R(409, Codigo("asientoNoDisponible")) : null))
        {
            await ElegirAsync(m.P);
            await m.P.Clic(m.P.Buscar("button", "aria-label", "Asiento 2, disponible"));
            await m.P.Clic(Confirmar(m.P));
            check(m.Api.Cantidad(Plano1) == 2 && m.P.Texto.Contains("Ese lugar ya no está disponible. No se vendió nada.")
                && !m.P.Texto.Contains("Elegiste el asiento") && Tickets(m.P).Count == 0 && m.Api.Cantidad(Ventas) == 1,
                "a taken seat refreshes the map and shows nothing as sold");
        }
        var planos = 0;
        await using (var m = await AbrirAsync((c, _) => c switch { Ventas => R(409, Codigo("asientoNoDisponible")), Plano1 => R(200, ++planos == 1 ? Libre1 : Lleno1), _ => null }))
        {
            await ElegirAsync(m.P);
            await m.P.Clic(Confirmar(m.P));
            check(m.P.Texto.Contains("No quedan lugares para este viaje. No se vendió nada.") && Tickets(m.P).Count == 0, "the last place lost is reported as no room");
        }
        await using (var m = await AbrirAsync((c, _) => c == Ventas ? R(409, Codigo("servicioYaSalio")) : null))
        {
            await ElegirAsync(m.P);
            await m.P.Clic(Confirmar(m.P));
            check(m.P.Texto.Contains("El servicio ya salió. No se vendió nada.") && Confirmar(m.P) is null && m.P.Buscar("select", "id", "venta-origen") is not null
                && Tickets(m.P).Count == 0 && m.Api.Cantidad(Ventas) == 1, "a departed service goes back to the search");
        }
        foreach (var (codigo, mensaje) in new[]
        {
            ("vendedorSinAgencia", "La cuenta no tiene una agencia asignada. Pedísela al administrador."),
            ("vendedorNoAutorizado", "La cuenta no puede operar en el mostrador."),
            ("claveReutilizada", "La clave de la venta ya se usó con otro contenido."),
        })
        {
            await using var m = await AbrirAsync((c, _) => c == Ventas ? R(codigo == "claveReutilizada" ? 409 : 403, Codigo(codigo, mensaje)) : null);
            await ElegirAsync(m.P);
            await m.P.Clic(Confirmar(m.P));
            check(m.P.Texto.Contains(mensaje) && m.P.Texto.Contains("No se vendió nada") && Tickets(m.P).Count == 0 && m.Api.Cantidad(Ventas) == 1,
                $"{codigo} is explained without selling or looping");
        }
        await using (var m = await AbrirAsync((c, _) => c == Plano1 ? R(500, "") : null))
        {
            await ElegirAsync(m.P);
            check(m.P.Texto.Contains("No pudimos cargar los asientos") && Confirmar(m.P) is null && m.P.Boton("Reintentar asientos") is not null && !m.P.Texto.Contains("compra"),
                "a failed seat map can be retried and nothing can be sold meanwhile");
        }
    }

    static Task<(int, string)> Cortada() => Task.FromException<(int, string)>(new TaskCanceledException());
    const string NoSabemos = "No sabemos si la venta se registró";
    const string Reintentar = "Reintentar la misma venta";

    public static async Task ConcurrenteTrasRespuestaPerdida(Action<bool, string> check)
    {
        var intentos = 0;
        await using var m = await AbrirAsync((c, _) => c == Ventas
            ? ++intentos switch { 1 => Cortada(), 2 => R(409, Codigo("ventaConcurrente")), _ => R(200, Sentada) } : null);
        var p = m.P;
        await ElegirAsync(p);
        await p.Clic(Confirmar(p));
        await p.Clic(p.Boton(Reintentar));
        check(p.Texto.Contains(NoSabemos) && !p.Texto.Contains("No se vendió") && p.Boton(Reintentar) is not null && Tickets(p).Count == 0,
            "a busy retry after a lost response never claims nothing was sold");
        await p.Clic(p.Boton(Reintentar));
        var cuerpos = m.Api.Pedidos.Where(x => x.Clave == Ventas).Select(x => x.Cuerpo).ToList();
        check(cuerpos.Count == 3 && cuerpos.Distinct().Count() == 1, "it keeps the same key and body");
        check(Tickets(p).Count == 1 && p.Texto.Contains("Venta CO-12 registrada.") && p.Boton(Reintentar) is null, "and ends in a single registered sale");

        await using var s = await AbrirAsync((c, _) => c == Ventas ? R(409, Codigo("ventaConcurrente")) : null);
        await ElegirAsync(s.P);
        await s.P.Clic(Confirmar(s.P));
        check(s.P.Texto.Contains("No se vendió: otra operación estaba usando los mismos datos. Reintentá la misma venta.") && !s.P.Texto.Contains(NoSabemos),
            "without a lost response the busy message is unchanged");
    }

    public static async Task EstadosAjenosTrasRespuestaPerdida(Action<bool, string> check)
    {
        foreach (var (status, body) in new[] { (408, ""), (429, ""), (302, ""), (409, ""), (409, Codigo("otroCodigo")) })
        {
            var intentos = 0;
            await using var m = await AbrirAsync((c, _) => c == Ventas ? ++intentos switch { 1 => Cortada(), 2 => R(status, body), _ => R(200, Sentada) } : null);
            var p = m.P;
            await ElegirAsync(p);
            await p.Clic(Confirmar(p));
            await p.Clic(p.Boton(Reintentar));
            var nombre = $"{status} {body} after a lost response";
            check(p.Texto.Contains(NoSabemos) && !p.Texto.Contains("No se vendió") && p.Boton(Reintentar) is not null && Confirmar(p) is null,
                nombre + " is still unknown");
            await p.Clic(p.Boton(Reintentar));
            var cuerpos = m.Api.Pedidos.Where(x => x.Clave == Ventas).Select(x => x.Cuerpo).ToList();
            check(cuerpos.Count == 3 && cuerpos.Distinct().Count() == 1 && Tickets(p).Count == 1, nombre + " keeps the key");
        }
        foreach (var (status, body) in new[]
        {
            (400, "\"El importe esperado es obligatorio.\""), (404, ""),
            (409, """{"codigo":"importeCambiado","mensaje":"El importe cambió.","importeActual":350.00}"""),
            (409, RechazoParados()), (409, Codigo("asientoNoDisponible")), (409, Codigo("servicioYaSalio")), (409, Codigo("claveReutilizada")),
        })
        {
            var intentos = 0;
            await using var m = await AbrirAsync((c, _) => c == Ventas ? ++intentos == 1 ? Cortada() : R(status, body) : null);
            await ElegirAsync(m.P);
            await m.P.Clic(Confirmar(m.P));
            await m.P.Clic(m.P.Boton(Reintentar));
            check(m.P.Boton(Reintentar) is null && !m.P.Texto.Contains(NoSabemos) && Tickets(m.P).Count == 0,
                $"{status} {body} is definitive even after a lost response");
        }
        foreach (var codigo in new[] { "vendedorSinAgencia", "vendedorNoAutorizado" })
        {
            var intentos = 0;
            await using var m = await AbrirAsync((c, _) => c == Ventas ? ++intentos == 1 ? Cortada() : R(403, Codigo(codigo)) : null);
            await ElegirAsync(m.P);
            await m.P.Clic(Confirmar(m.P));
            await m.P.Clic(m.P.Boton(Reintentar));
            check(m.P.Boton(Reintentar) is not null && m.P.Texto.Contains(NoSabemos), codigo + " after a lost response keeps the pending sale");
        }
    }

    // El aviso del navegador antes de recargar o cerrar: se observa en las llamadas de NavigationLock.
    static int Activaciones(ApiFalsa api) => api.Llamadas.Count(x => x.EndsWith(".enableNavigationPrompt"));
    static bool Pregunta(ApiFalsa api) =>
        api.Llamadas.LastOrDefault(x => x.EndsWith("NavigationPrompt"))?.EndsWith(".enableNavigationPrompt") == true;

    public static async Task AvisoAlSalir(Action<bool, string> check)
    {
        var intentos = 0;
        await using var m = await AbrirAsync((c, _) => c == Ventas ? ++intentos switch { 1 => R(500, ""), 2 => R(401, ""), _ => R(200, Sentada) } : null);
        var enMostrador = true;
        RenderFragment cuerpo = b => { if (enMostrador) { b.OpenComponent<Mostrador>(0); b.CloseComponent(); } };
        Task<Pantalla> Abrir() => m.Api.MontarAsync(typeof(MainLayout), new() { ["Body"] = cuerpo });

        var p = await Abrir();
        await ElegirAsync(p);
        check(!Pregunta(m.Api), "nothing is asked without a pending sale");
        await p.Clic(Confirmar(p));
        check(Pregunta(m.Api) && Activaciones(m.Api) == 1, "a pending sale asks before leaving, with a single lock");
        await p.Clic(p.Boton(Reintentar));
        check(!m.Api.Sesion.Estado.Autenticada && Pregunta(m.Api), "it keeps asking after the session is lost");

        enMostrador = false;
        var antes = Activaciones(m.Api);
        await Abrir();
        check(Activaciones(m.Api) == antes + 1 && Pregunta(m.Api), "it asks on pages other than the counter");

        await m.Api.IngresarAsync("vendedor", new string('B', 42) + "A");
        enMostrador = true;
        antes = Activaciones(m.Api);
        var ajena = await Abrir();
        check(ajena.Boton(Reintentar) is null && Activaciones(m.Api) == antes + 1 && Pregunta(m.Api), "it asks after signing in as another account");

        await m.Api.SalirAsync();
        await m.Api.IngresarAsync("vendedor");
        var propia = await Abrir();
        check(Pregunta(m.Api), "the owner is still asked before retrying");
        await propia.Clic(propia.Boton(Reintentar));
        check(Tickets(propia).Count == 1 && !Pregunta(m.Api), "it stops asking when the sale resolves");

        // La respuesta llega cuando el vendedor ya está en otra página.
        var espera = new TaskCompletionSource<(int, string)>();
        await using var n = await AbrirAsync((c, _) => c == Ventas ? espera.Task : null);
        var lejos = true;
        RenderFragment otroCuerpo = b => { if (lejos) { b.OpenComponent<Mostrador>(0); b.CloseComponent(); } };
        var q = await n.Api.MontarAsync(typeof(MainLayout), new() { ["Body"] = otroCuerpo });
        await ElegirAsync(q);
        var envio = q.Clic(Confirmar(q));
        check(Pregunta(n.Api), "it asks while the sale is being sent");
        lejos = false;
        await q.Dispatcher.InvokeAsync(() => n.Api.Servicios.GetRequiredService<NavigationManager>().NavigateTo("horarios"));
        check(q.Buscar("select", "id", "venta-origen") is null && Pregunta(n.Api), "and still asks from another page");
        espera.SetResult((201, Sentada));
        await envio;
        check(!Pregunta(n.Api), "it stops asking when the sale resolves away from the counter");
    }

    // Mostrador dentro del layout: «Ir» cambia de página como la navegación del circuito.
    sealed class Circuito(Mostrador_ m, Func<bool, Task> ir, Pantalla q) : IAsyncDisposable
    {
        public ApiFalsa Api => m.Api;
        public Pantalla P = q;
        public Task Ir(bool mostrador) => ir(mostrador);
        public ValueTask DisposeAsync() => m.DisposeAsync();
    }

    static async Task<Circuito> CircuitoAsync(Func<string, string?, Task<(int, string)>?> ruta)
    {
        var m = await AbrirAsync(ruta);
        var enMostrador = true;
        RenderFragment cuerpo = b => { if (enMostrador) { b.OpenComponent<Mostrador>(0); b.CloseComponent(); } };
        var q = await m.Api.MontarAsync(typeof(MainLayout), new() { ["Body"] = cuerpo });
        return new(m, async mostrador =>
        {
            enMostrador = mostrador;
            await q.Dispatcher.InvokeAsync(() => m.Api.Servicios.GetRequiredService<NavigationManager>().NavigateTo(mostrador ? "mostrador" : "horarios"));
        }, q);
    }

    // Confirma la venta, se va a otra página y ahí llega la respuesta.
    static async Task ResolverLejosAsync(Circuito c, TaskCompletionSource<(int, string)> espera, (int, string) respuesta)
    {
        var envio = c.P.Clic(Confirmar(c.P));
        await c.Ir(false);
        espera.SetResult(respuesta);
        await envio;
    }

    public static async Task RechazoEnOtraPagina(Action<bool, string> check)
    {
        const string Cambio = "El importe cambió de $ 300,00 a $ 350,00. No se vendió nada.";
        const string Ocupado = "Ese lugar ya no está disponible. No se vendió nada.";
        var importe = (409, """{"codigo":"importeCambiado","mensaje":"El importe cambió.","importeActual":350.00}""");

        var espera = new TaskCompletionSource<(int, string)>();
        var envios = 0;
        await using (var c = await CircuitoAsync((r, _) => r == Ventas ? ++envios == 1 ? espera.Task : R(201, Sentada) : null))
        {
            await ElegirAsync(c.P);
            await c.P.Cambiar(c.P.Buscar("input", "id", "venta-nombre"), "Ana");
            await c.P.Clic(c.P.Buscar("button", "aria-label", "Asiento 3, disponible"));
            var antes = c.Api.Pedidos.Count;
            await ResolverLejosAsync(c, espera, importe);
            check(c.Api.Pedidos.Count == antes + 1 && !Pregunta(c.Api), "a rejection away from the counter calls nothing else and asks nothing on reload");
            await c.Ir(true);
            check(c.P.Texto.Contains(Cambio) && Confirmar(c.P, "$ 350,00")?.Deshabilitado == true
                && c.P.Buscar("input", "id", "venta-nombre")?.Valor("value") == "Ana", "coming back shows the changed price on the sent trip");
            await c.Ir(false);
            await c.Ir(true);
            check(!c.P.Texto.Contains("No se vendió") && Confirmar(c.P, "$ 350,00") is null, "it is not shown on a later visit");
        }

        espera = new();
        envios = 0;
        await using (var c = await CircuitoAsync((r, _) => r == Ventas ? ++envios == 1 ? espera.Task : R(201, Sentada) : null))
        {
            await ElegirAsync(c.P);
            await c.P.Clic(c.P.Buscar("button", "aria-label", "Asiento 3, disponible"));
            await ResolverLejosAsync(c, espera, importe);
            await c.Ir(true);
            await c.P.Marcar(Casillero(c.P), true);
            await c.P.Clic(Confirmar(c.P, "$ 350,00"));
            var cuerpos = Cuerpos(c.Api);
            check(cuerpos.Count == 2 && cuerpos[1].GetProperty("tramos")[0].GetProperty("numeroAsiento").GetRawText() == "3" && Tickets(c.P).Count == 1,
                "the chosen seat is restored with the sent trip");
            await c.P.Clic(c.P.Boton("Nueva venta"));
            check(!c.P.Texto.Contains("No se vendió"), "it is not shown after a new sale");
        }

        espera = new();
        await using (var c = await CircuitoAsync((r, _) => r == Ventas ? espera.Task : null))
        {
            await ElegirAsync(c.P);
            await c.P.Clic(c.P.Buscar("button", "aria-label", "Asiento 2, disponible"));
            await ResolverLejosAsync(c, espera, (409, Codigo("asientoNoDisponible")));
            await c.Api.SalirAsync();
            await c.Api.IngresarAsync("vendedor", new string('B', 42) + "A");
            await c.Ir(true);
            check(!c.P.Texto.Contains("No se vendió") && Confirmar(c.P) is null, "another account does not see the rejection");
            await c.Ir(false);
            await c.Api.SalirAsync();
            await c.Api.IngresarAsync("vendedor");
            await c.Ir(true);
            check(c.P.Texto.Contains(Ocupado) && Confirmar(c.P) is not null, "the owner sees the lost seat on the sent trip");
            await BuscarAsync(c.P);
            check(!c.P.Texto.Contains("No se vendió"), "it is not shown after a new search");
            await c.Ir(false);
            await c.Ir(true);
            check(!c.P.Texto.Contains("No se vendió"), "nor on a later visit");
        }

        foreach (var (respuesta, texto) in new[]
        {
            ((409, Codigo("servicioYaSalio")), "El servicio ya salió. No se vendió nada."),
            ((409, RechazoParados()), "No quedan asientos. No se vendió nada."),
            ((403, Codigo("vendedorSinAgencia", "Sin agencia.")), "No se vendió nada."),
        })
        {
            espera = new();
            await using var c = await CircuitoAsync((r, _) => r == Ventas ? espera.Task : null);
            await ElegirAsync(c.P);
            await ResolverLejosAsync(c, espera, respuesta);
            await c.Ir(true);
            check(c.P.Texto.Contains(texto), "resolved away: " + texto);
        }

        espera = new();
        await using (var c = await CircuitoAsync((r, _) => r == Ventas ? espera.Task : null))
        {
            await ElegirAsync(c.P);
            await ResolverLejosAsync(c, espera, (201, Sentada));
            await c.Ir(true);
            check(Tickets(c.P).Count == 1 && !c.P.Texto.Contains("No se vendió"), "a sale completed away still shows its tickets");
        }

        // Vuelve antes de que llegue la respuesta.
        espera = new();
        await using (var c = await CircuitoAsync((r, _) => r == Ventas ? espera.Task : null))
        {
            await ElegirAsync(c.P);
            var envio = c.P.Clic(Confirmar(c.P));
            await c.Ir(false);
            await c.Ir(true);
            espera.SetResult(importe);
            await envio;
            check(c.P.Texto.Contains(Cambio) && c.P.Boton(Reintentar) is null, "back before the answer: the rejection shows when it arrives");
            check(c.P.Boton("Reimprimir una venta") is { Deshabilitado: false }, "and the page stops treating the sale as pending");
        }
    }

    const string Registrando = "Registrando la venta…";

    // Confirma, se va y vuelve antes de la respuesta: el formulario reabierto no puede mandar otro envío.
    static async Task<Task> VolverEnVueloAsync(Circuito c, Action<bool, string> check, string nombre)
    {
        await ElegirAsync(c.P);
        var envio = c.P.Clic(Confirmar(c.P));
        await c.Ir(false);
        await c.Ir(true);
        check(c.P.Boton(Registrando)?.Deshabilitado == true && c.P.Boton(Reintentar) is null && !c.P.Texto.Contains("No se vendió")
            && !c.P.Texto.Contains(NoSabemos), nombre + ": back before the answer the sale is still being sent");
        _ = c.P.Clic(c.P.Boton(Registrando) ?? c.P.Boton(Reintentar)); // sin esperar: un segundo envío no contestaría todavía
        check(c.Api.Cantidad(Ventas) == 1, nombre + ": and no second request is sent");
        return envio;
    }

    public static async Task UnSoloEnvio(Action<bool, string> check)
    {
        foreach (var (nombre, respuesta, esperado) in new (string, (int, string)?, string)[]
        {
            ("success", (201, Sentada), "Venta CO-12 registrada."),
            ("rejection", (409, Codigo("asientoNoDisponible")), "Ese lugar ya no está disponible. No se vendió nada."),
            ("account rejection", (403, Codigo("vendedorSinAgencia", "Sin agencia.")), "No se vendió nada."),
            ("lost response", null, NoSabemos),
            ("busy", (409, Codigo("ventaConcurrente")), "No se vendió: otra operación estaba usando los mismos datos."),
            ("expired session", (401, ""), "Necesitás ingresar"),
        })
        {
            var espera = new TaskCompletionSource<(int, string)>();
            var envios = 0;
            await using var c = await CircuitoAsync((r, _) => r == Ventas ? ++envios == 1 ? espera.Task : R(200, Sentada) : null);
            var envio = await VolverEnVueloAsync(c, check, nombre);
            if (respuesta is { } r) espera.SetResult(r);
            else espera.SetException(new TaskCanceledException());
            await envio;
            check(c.P.Texto.Contains(esperado) && c.P.Boton(Registrando) is null, nombre + ": the reopened form shows the outcome");
            if (nombre is "lost response" or "busy")
            {
                check(c.P.Boton(Reintentar) is { Deshabilitado: false }, nombre + ": and enables the retry");
                await c.P.Clic(c.P.Boton(Reintentar));
                var cuerpos = c.Api.Pedidos.Where(x => x.Clave == Ventas).Select(x => x.Cuerpo).ToList();
                check(cuerpos.Count == 2 && cuerpos[0] == cuerpos[1] && Tickets(c.P).Count == 1, nombre + ": which sends the same sale");
            }
        }

        // El éxito del primer envío no puede pisar la venta siguiente.
        {
            var espera = new TaskCompletionSource<(int, string)>();
            var envios = 0;
            await using var c = await CircuitoAsync((r, _) => r == Ventas ? ++envios == 1 ? espera.Task : R(500, "") : null);
            var envio = await VolverEnVueloAsync(c, check, "next sale");
            espera.SetResult((201, Sentada));
            await envio;
            await c.P.Clic(c.P.Boton("Nueva venta"));
            await ElegirAsync(c.P);
            await c.P.Clic(c.P.Buscar("button", "aria-label", "Asiento 3, disponible"));
            await c.P.Clic(Confirmar(c.P));
            var cuerpos = Cuerpos(c.Api);
            check(cuerpos.Count == 2 && Clave(cuerpos[0]) != Clave(cuerpos[1]) && c.P.Texto.Contains(NoSabemos) && Tickets(c.P).Count == 0
                && Pregunta(c.Api), "next sale: its lost response keeps it pending");
        }

        // Resguardo: una respuesta de una venta que ya no es la pendiente no cambia nada.
        foreach (var respuesta in new[] { (201, Sentada), (409, Codigo("asientoNoDisponible")) })
        {
            var espera = new TaskCompletionSource<(int, string)>();
            await using var c = await CircuitoAsync((r, _) => r == Ventas ? espera.Task : null);
            await ElegirAsync(c.P);
            var envio = c.P.Clic(Confirmar(c.P));
            var venta = c.Api.Servicios.GetRequiredService<VentasEnCurso>().De(new string('A', 43));
            var otra = venta.SinConfirmar! with { };
            otra = otra with { Solicitud = new() { ClaveVenta = Guid.NewGuid(), Tramos = otra.Solicitud.Tramos, ImporteEsperado = 300 } };
            venta.SinConfirmar = otra;
            espera.SetResult(respuesta);
            await envio;
            check(ReferenceEquals(venta.SinConfirmar, otra) && venta.Registrada is null && venta.Rechazo is null,
                $"a {respuesta.Item1} for a sale that is no longer pending changes nothing");
        }

        // Un error inesperado también libera el envío, y no dice qué pasó con la venta.
        {
            var espera = new TaskCompletionSource<(int, string)>();
            await using var c = await CircuitoAsync((r, _) => r == Ventas ? espera.Task : null);
            var envio = await VolverEnVueloAsync(c, check, "unexpected error");
            espera.SetException(new InvalidOperationException("inesperado"));
            await envio;
            check(c.P.Boton(Reintentar) is { Deshabilitado: false } && c.P.Texto.Contains(NoSabemos) && Pregunta(c.Api),
                "unexpected error: the retry is enabled and the sale stays unknown");
        }
    }

    public static async Task Reimpresion(Action<bool, string> check)
    {
        var detalle = Venta(Ticket(1, "Ombúes", "Colonia", 2, false), extra: ",\"nombrePasajero\":\"Ana Prueba\",\"contactoPasajero\":\"099 000 000\"");
        foreach (var rol in new[] { "vendedor", "administrador" })
        {
            await using var m = await AbrirAsync((c, _) => c switch { "GET /api/mostrador/ventas/CO-12" => R(200, detalle), "GET /api/mostrador/ventas/CO-99" => R(404, ""), _ => null }, rol: rol);
            var p = m.P;
            await p.Clic(p.Boton("Reimprimir una venta"));
            Nodo? Formulario() => p.Arbol().Todos().FirstOrDefault(n => n.Etiqueta == "form");
            await p.Cambiar(p.Buscar("input", "id", "numero-venta"), " co-12 ");
            await p.Enviar(Formulario());
            var tickets = Tickets(p);
            check(tickets.Count == 1 && tickets[0].Todos().FirstOrDefault(n => n.Etiqueta == "path")?.Valor("d") == CodigoQr.Codificar(Qr1).CaminoSvg()
                && tickets[0].TextoCompleto().Contains("No es un comprobante fiscal"), $"{rol} reprints the sale by number with the same QR");
            check(p.Texto.Contains("Ana Prueba") && p.Texto.Contains("099 000 000") && !tickets.Any(t => t.TextoCompleto().Contains("Ana Prueba") || t.TextoCompleto().Contains("099")),
                $"{rol} sees name and contact on screen, never on the ticket");
            await p.Clic(p.Boton("Imprimir tickets"));
            check(m.Api.Llamadas.Contains("print"), $"{rol} can print the reprint");
            await p.Cambiar(p.Buscar("input", "id", "numero-venta"), "CO-99");
            await p.Enviar(Formulario());
            check(p.Texto.Contains("No encontramos una venta de mostrador con ese número.") && Tickets(p).Count == 0 && !p.Texto.Contains("Ana Prueba"), $"{rol} unknown number shows nothing");
            var antes = m.Api.Pedidos.Count;
            await p.Cambiar(p.Buscar("input", "id", "numero-venta"), "../x?a=1");
            await p.Enviar(Formulario());
            check(m.Api.Pedidos.Count == antes, $"{rol} a malformed number is not sent");
            check(m.Api.Cantidad(Ventas) == 0, $"{rol} reprinting never sells");
        }
    }
}
