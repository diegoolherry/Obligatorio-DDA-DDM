using Web_App.Components.Pages.Pasajero;
using Web_App.Models.Authentication;
using Web_App.Models.Operational;
using Web_App.Models.Purchase;
using Web_App.Services.Authentication;
using Web_App.Services.Purchase;

var total = 0;
var passed = 0;

void Verificar(bool condicion, string nombre)
{
    total++;
    if (condicion) { passed++; Console.WriteLine($"PASS {nombre}"); }
    else Console.WriteLine($"FAIL {nombre}");
}

async Task Caso(string nombre, Func<Task> prueba)
{
    try { await prueba(); }
    catch (Exception e) { total++; Console.WriteLine($"FAIL {nombre}: {e.GetType().Name} {e.Message}"); }
}

const string Cuerpo = """
[
  {"compraId":"C-1","confirmadoUtc":"2026-12-01T13:30:00Z","importeTotal":450.50,"moneda":"UYU","estadoPago":"aprobado",
   "origenNombre":"Ombues","destinoNombre":"Colonia","salida":"2026-12-10T08:00:00",
   "tickets":[
     {"ticketId":"T-1","estado":"sinUsar","servicioId":"S-1","tramoId":"TR-1","origenNombre":"Ombues","destinoNombre":"Radial","salida":"2026-12-10T08:00:00","llegada":"2026-12-10T08:40:00","politicaAsiento":"asignacionAutomatica","numeroAsiento":null,"qrOpaco":"QR-OPACO-1","usadoUtc":null},
     {"ticketId":"T-2","estado":"utilizado","servicioId":"S-1","tramoId":"TR-2","origenNombre":"Radial","destinoNombre":"Colonia","salida":"2026-12-10T08:40:00","llegada":"2026-12-10T09:30:00","politicaAsiento":"asignacionAutomatica","numeroAsiento":7,"qrOpaco":"QR-OPACO-2","usadoUtc":"2026-12-10T11:45:00Z"}
   ]},
  {"compraId":"C-2","confirmadoUtc":"2026-11-20T10:00:00Z","importeTotal":120,"moneda":"UYU","estadoPago":"devolucionPendiente",
   "origenNombre":"Colonia","destinoNombre":"Ombues","salida":null,
   "tickets":[
     {"ticketId":"T-3","estado":"vencido","servicioId":"S-2","tramoId":"TR-3","origenNombre":"Colonia","destinoNombre":"Ombues","salida":"2026-11-25T18:00:00","llegada":"2026-11-25T19:00:00","politicaAsiento":"sinAsiento","numeroAsiento":null,"qrOpaco":"QR-OPACO-3","usadoUtc":null}
   ]}
]
""";

static RespuestaApiAdministracion R(bool ok, int? st, string? body, string msg) => new(ok, st, body, msg, null);

await Caso("200 realista", async () =>
{
    var s = new FakeSession(R(true, 200, Cuerpo, "ok"));
    var r = await new MisComprasCliente(s).ListarAsync();
    Verificar(r.Error is null && r.Datos is { Count: 2 } && r.EstadoHttp == 200, "200: dos compras sin error");
    Verificar(s.Calls.Count == 1 && s.Calls[0].Rol == "auth" && s.Calls[0].Metodo == HttpMethod.Get && s.Calls[0].Ruta == "api/compras" && s.Calls[0].Json is null,
        "200: una sola llamada GET api/compras por SolicitarAutenticadaAsync");
    var c1 = r.Datos![0];
    var c2 = r.Datos[1];
    Verificar(c1.CompraId == "C-1" && c1.ImporteTotal == 450.50m && c1.Moneda == "UYU" && c1.EstadoPago == EstadoPago.Aprobado
        && c1.OrigenNombre == "Ombues" && c1.DestinoNombre == "Colonia" && c1.Salida == new DateTime(2026, 12, 10, 8, 0, 0)
        && c1.ConfirmadoUtc.ToUniversalTime() == new DateTime(2026, 12, 1, 13, 30, 0, DateTimeKind.Utc), "200: campos de la compra 1");
    Verificar(c2.CompraId == "C-2" && c2.EstadoPago == EstadoPago.DevolucionPendiente && c2.Salida is null && c2.ImporteTotal == 120m, "200: campos de la compra 2");
    Verificar(c1.Tickets.Count == 2 && c2.Tickets.Count == 1, "200: cantidad de tickets");
    var t1 = c1.Tickets[0]; var t2 = c1.Tickets[1]; var t3 = c2.Tickets[0];
    Verificar(t1.TicketId == "T-1" && t1.Estado == EstadoTicket.SinUsar && t1.ServicioId == "S-1" && t1.TramoId == "TR-1"
        && t1.OrigenNombre == "Ombues" && t1.DestinoNombre == "Radial" && t1.Salida == new DateTime(2026, 12, 10, 8, 0, 0)
        && t1.Llegada == new DateTime(2026, 12, 10, 8, 40, 0) && t1.PoliticaAsiento == PoliticaAsiento.AsignacionAutomatica
        && t1.NumeroAsiento is null && t1.QrOpaco == "QR-OPACO-1" && t1.UsadoUtc is null, "200: ticket sinUsar con asiento null");
    Verificar(t2.Estado == EstadoTicket.Utilizado && t2.NumeroAsiento == 7 && t2.QrOpaco == "QR-OPACO-2"
        && t2.UsadoUtc?.ToUniversalTime() == new DateTime(2026, 12, 10, 11, 45, 0, DateTimeKind.Utc), "200: ticket utilizado con asiento 7 y UsadoUtc");
    Verificar(t3.Estado == EstadoTicket.Vencido && t3.PoliticaAsiento == PoliticaAsiento.SinAsiento && t3.NumeroAsiento is null, "200: ticket vencido sinAsiento");
});

await Caso("ticket anulado", async () =>
{
    var cuerpo = Cuerpo.Replace("\"sinUsar\"", "\"anulado\"");
    var r = await new MisComprasCliente(new FakeSession(R(true, 200, cuerpo, "ok"))).ListarAsync();
    Verificar(r.Error is null && r.Datos![0].Tickets[0].Estado == EstadoTicket.Anulado, "anulado: se deserializa sin error");
});

await Caso("lista vacia", async () =>
{
    var r = await new MisComprasCliente(new FakeSession(R(true, 200, "[]", "ok"))).ListarAsync();
    Verificar(r.Error is null && r.Datos is { Count: 0 } && r.EstadoHttp == 200, "[] devuelve lista vacia sin error");
});

await Caso("fallos HTTP", async () =>
{
    foreach (var (st, msg) in new[] { (401, "Sesion vencida."), (500, "Fallo del servidor.") })
    {
        var r = await new MisComprasCliente(new FakeSession(R(false, st, null, msg))).ListarAsync();
        Verificar(r.Datos is null && r.EstadoHttp == st && r.Error == msg, $"{st}: Datos null, estado conservado y mensaje de la sesion");
    }
});

await Caso("formato invalido", async () =>
{
    var casos = new (string? Cuerpo, string Nombre)[]
    {
        ("{no es json", "JSON malformado"),
        ("", "cuerpo vacio"),
        (null, "cuerpo nulo"),
        (Cuerpo.Replace("\"aprobado\"", "\"inventado\""), "estadoPago desconocido"),
        (Cuerpo.Replace("\"sinUsar\"", "\"inventado\""), "estado de ticket desconocido"),
        (Cuerpo.Replace("\"sinAsiento\"", "\"otra\""), "politicaAsiento desconocida"),
        ("null", "literal null"),
    };
    foreach (var (cuerpo, nombre) in casos)
    {
        var r = await new MisComprasCliente(new FakeSession(R(true, 200, cuerpo, "ok"))).ListarAsync();
        Verificar(r.Datos is null && r.Error == MisComprasCliente.ErrorFormato && r.EstadoHttp == 200, $"{nombre}: Datos null y ErrorFormato");
    }
});

await Caso("FIN-048 va parado", async () =>
{
    var cuerpo = Cuerpo.Replace("\"ticketId\":\"T-1\",", "\"ticketId\":\"T-1\",\"parado\":true,");
    await using var api = new ApiFalsa();
    await api.IngresarAsync("pasajero");
    api.Ruta = (clave, _) => clave == "GET /api/compras" ? Task.FromResult((200, cuerpo)) : null;
    var pantalla = await api.MontarAsync(typeof(MisCompras));
    var texto = pantalla.Texto;
    Verificar(texto.Contains("Salida 10/12/2026 08:00 · llegada 08:40 · Va parado") && !texto.Contains("asiento sin informar"),
        "Mis compras muestra «Va parado» en lugar del asiento");
    Verificar(texto.Contains("llegada 09:30 · asiento 7") && texto.Contains("sin asiento asignado"),
        "los tickets sentados y sin numerar no cambian");
});

Verificar(MisCompras.TextoTicket(EstadoTicket.SinUsar) == "Sin usar", "TextoTicket SinUsar");
Verificar(MisCompras.TextoTicket(EstadoTicket.Utilizado) != "Sin usar" && MisCompras.TextoTicket(EstadoTicket.Utilizado) == "Validado", "TextoTicket Utilizado no es Sin usar");
Verificar(MisCompras.TextoTicket(EstadoTicket.Vencido) != "Sin usar" && MisCompras.TextoTicket(EstadoTicket.Vencido) == "Vencido", "TextoTicket Vencido no es Sin usar");
Verificar(MisCompras.TextoTicket(EstadoTicket.Anulado) == "Anulado", "TextoTicket Anulado no se presenta como vencido");
Verificar(MisCompras.MostrarQr(EstadoTicket.SinUsar) && !new[] { EstadoTicket.Utilizado, EstadoTicket.Vencido, EstadoTicket.Anulado }.Any(MisCompras.MostrarQr), "solo SinUsar muestra QR; Anulado no");
Verificar(MisCompras.MotivoSinQr(new TicketPasajeroDto { Estado = EstadoTicket.Anulado, UsadoUtc = DateTime.UtcNow })
    == "El pago de esta compra fue devuelto. Este ticket está anulado y no sirve para viajar.", "motivo de ticket anulado (aunque tenga UsadoUtc)");
Verificar(MisCompras.MotivoSinQr(new TicketPasajeroDto { Estado = EstadoTicket.Vencido }) == "El día de este viaje ya pasó. No se muestra el QR.", "motivo de ticket vencido intacto");
Verificar(MisCompras.TextoPago(EstadoPago.Aprobado) == "Pagada", "TextoPago Aprobado");
Verificar(MisCompras.TextoPago(EstadoPago.DevolucionPendiente) == "Devolución en curso", "TextoPago DevolucionPendiente");
Verificar(MisCompras.TextoPago(EstadoPago.Devuelto) == "Pago devuelto", "TextoPago Devuelto");
Verificar(new[] { EstadoPago.DevolucionPendiente, EstadoPago.Devuelto }.All(e => MisCompras.TextoPago(e) != MisCompras.TextoPago(EstadoPago.Aprobado)), "TextoPago no presenta devoluciones como pagadas");

Console.WriteLine($"{passed}/{total} PASS");
return passed == total && total > 0 ? 0 : 1;

sealed class FakeSession(params RespuestaApiAdministracion[] responses) : ISesionCliente
{
    private readonly Queue<RespuestaApiAdministracion> _responses = new(responses);
    public List<(string Rol, HttpMethod Metodo, string Ruta, string? Json)> Calls { get; } = [];
    public EstadoSesion Estado => new(true, false, RolIngreso.Pasajero);
    public Task<ResultadoAutenticacion> IngresarAsync(SolicitudIngresoDto solicitud) => throw new NotImplementedException();
    public Task<ResultadoAutenticacion> SalirAsync() => throw new NotImplementedException();
    public Task<ResultadoAutenticacion> ConsultarIdentidadAsync() => throw new NotImplementedException();
    public Task<ResultadoAutenticacion> ProbarPasajeroAsync() => throw new NotImplementedException();
    public Task<ResultadoAutenticacion> ProbarAdministradorAsync() => throw new NotImplementedException();
    public Task<RespuestaApiAdministracion> SolicitarAdministradorAsync(HttpMethod metodo, string ruta, string? json = null)
    { Calls.Add(("admin", metodo, ruta, json)); return Task.FromResult(_responses.Dequeue()); }
    public Task<RespuestaApiAdministracion> SolicitarAutenticadaAsync(HttpMethod metodo, string ruta, string? json = null)
    { Calls.Add(("auth", metodo, ruta, json)); return Task.FromResult(_responses.Dequeue()); }
    public void Descartar() { }
}
