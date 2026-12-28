using Web_App.Models.Authentication;
using Web_App.Models.Operational;
using Web_App.Services.Authentication;
using Web_App.Services.Operational;

try
{
    var checks = new Checks();
    await checks.RunAsync();
    await checks.MaximoParadosAsync();
    Console.WriteLine($"{checks.Count}/{checks.Count} Web vehicle checks passed.");
    return 0;
}
catch (Exception exception)
{
    Console.Error.WriteLine(exception.ToString());
    return 1;
}

sealed class Checks
{
    public int Count { get; private set; }
    private void Equal<T>(T expected, T actual, string name)
    {
        if (!EqualityComparer<T>.Default.Equals(expected, actual)) throw new Exception($"{name}: expected {expected}, got {actual}.");
        Count++;
    }
    private void True(bool value, string name) { if (!value) throw new Exception(name); Count++; }
    private static RespuestaApiAdministracion R(bool ok, int? st, string? body, string msg, string? motivo = null) => new(ok, st, body, msg, motivo);

    public async Task RunAsync()
    {
        // GET vehiculos
        var s = new FakeSession(R(true, 200, """[{"id":"VE-28","nombre":"Vehículo académico de 28 asientos","cantidadAsientos":28},{"id":"VE-46","nombre":"Vehículo académico de 46 asientos","cantidadAsientos":46}]""", "ok"));
        var c = new AdministracionOperativaCliente(s);
        var (vehiculos, errV) = await c.ListarVehiculosAsync();
        True(errV == null && vehiculos.Count == 2, "vehiculos listados");
        Equal(46, vehiculos[1].CantidadAsientos, "cantidadAsientos del vehiculo");
        Equal("VE-28", vehiculos[0].Id, "id del vehiculo");
        Equal("admin GET api/administracion/salidas/vehiculos", s.Calls[0].Rol + " " + s.Calls[0].Metodo + " " + s.Calls[0].Ruta, "ruta de vehiculos");

        // GET salidas por fecha
        s = new FakeSession(R(true, 200, """[{"salidaId":"SA-7","fecha":"2026-12-03","vehiculoId":"VE-46","cantidadAsientos":46},{"salidaId":"SA-8","fecha":"2026-12-03","vehiculoId":null,"cantidadAsientos":null}]""", "ok"));
        c = new AdministracionOperativaCliente(s);
        var (salidas, errS) = await c.ListarSalidasVehiculoAsync(new DateOnly(2026, 12, 3));
        True(errS == null && salidas.Count == 2, "salidas listadas");
        Equal("admin GET api/administracion/salidas?fecha=2026-12-03", s.Calls[0].Rol + " " + s.Calls[0].Metodo + " " + s.Calls[0].Ruta, "ruta de salidas con fecha invariante");
        Equal(46, salidas[0].CantidadAsientos, "asientos de la salida");
        True(salidas[1].VehiculoId == null && salidas[1].CantidadAsientos == null, "salida sin vehiculo");
        Equal(new DateOnly(2026, 12, 3), salidas[0].Fecha, "fecha de la salida");

        // Errores de lectura
        (vehiculos, errV) = await new AdministracionOperativaCliente(new FakeSession(R(false, 500, null, "fallo"))).ListarVehiculosAsync();
        True(vehiculos.Count == 0 && errV == "fallo", "error de lectura de vehiculos");
        (salidas, errS) = await new AdministracionOperativaCliente(new FakeSession(R(false, 400, null, "fijo", "La fecha debe tener el formato yyyy-MM-dd."))).ListarSalidasVehiculoAsync(new DateOnly(2026, 12, 3));
        True(salidas.Count == 0 && errS == "La fecha debe tener el formato yyyy-MM-dd.", "el motivo de la API se muestra en lecturas");

        // PUT cambio
        s = new FakeSession(R(true, 200, """{"salidaId":"SA-7","fecha":"2026-12-03","vehiculoId":"VE-28","cantidadAsientos":28}""", "ok"));
        c = new AdministracionOperativaCliente(s);
        var (cambiada, errC) = await c.CambiarVehiculoAsync("SA-7", "VE-28");
        True(errC == null && cambiada != null, "cambio exitoso");
        Equal(28, cambiada!.CantidadAsientos, "salida actualizada");
        Equal("admin PUT api/administracion/salidas/SA-7/vehiculo", s.Calls[0].Rol + " " + s.Calls[0].Metodo + " " + s.Calls[0].Ruta, "ruta del cambio");
        Equal("{\"vehiculoId\":\"VE-28\"}", s.Calls[0].Json, "cuerpo del cambio");

        // 409 / 400 muestran el mensaje de la API
        foreach (var (st, msg) in new[] { (409, "El asiento 40 ya está vendido y no existe en el vehículo nuevo."), (400, "El vehículo X no existe.") })
        {
            var (nulo, err) = await new AdministracionOperativaCliente(new FakeSession(R(false, st, null, "La API no pudo completar la operación.", msg))).CambiarVehiculoAsync("SA-7", "X");
            True(nulo == null && err == msg, $"{st} muestra el mensaje de la API");
        }
        var (n2, e2) = await new AdministracionOperativaCliente(new FakeSession(R(false, 404, null, "No encontrado."))).CambiarVehiculoAsync("SA-7", "X");
        True(n2 == null && e2 == "No encontrado.", "sin motivo usa el mensaje generico");
        var (n3, e3) = await new AdministracionOperativaCliente(new FakeSession(R(true, 200, "{no es json", "ok"))).CambiarVehiculoAsync("SA-7", "X");
        True(n3 == null && !string.IsNullOrEmpty(e3), "respuesta ilegible no se toma como exito");
        var (n4, e4) = await new AdministracionOperativaCliente(new FakeSession(R(true, 200, "", "ok"))).CambiarVehiculoAsync("SA-7", "X");
        True(n4 == null && !string.IsNullOrEmpty(e4), "respuesta vacia no se toma como exito");

        // Pagina
        var pagina = File.ReadAllText(Path.Combine(RaizWeb(), "Components/Pages/Admin/AdministracionOperativa.razor"));
        True(pagina.Contains("Vehículos por salida") && pagina.Contains("Cliente.ListarVehiculosAsync()") && pagina.Contains("Cliente.ListarSalidasVehiculoAsync(FechaServicios)")
            && pagina.Contains("Cliente.CambiarVehiculoAsync(") && pagina.Contains("Vehículo académico de") && pagina.Contains("Sin vehículo: no se ofrece plano")
            && pagina.Contains("Cambiar"), "la pagina muestra y cambia el vehiculo de cada salida");
        True(pagina.Contains("no representan la flota real") && !pagina.Contains("plano oficial") && !pagina.Contains("línea regular"), "no se afirma flota real ni planos oficiales");
    }

    private const string Modelos = """[{"id":"VE-22","nombre":"Vehículo académico de 22 asientos","cantidadAsientos":22,"maximoParados":0},{"id":"VE-28","nombre":"Vehículo académico de 28 asientos","cantidadAsientos":28,"maximoParados":0},{"id":"VE-42","nombre":"Vehículo académico de 42 asientos","cantidadAsientos":42,"maximoParados":10},{"id":"VE-46","nombre":"Vehículo académico de 46 asientos","cantidadAsientos":46,"maximoParados":0}]""";
    private const string Listar = "GET /api/administracion/salidas/vehiculos";
    private const string Guardar = "PUT /api/administracion/salidas/vehiculos/VE-28/maximo-parados";
    private static Task<(int, string)> Http(int status, string body) => Task.FromResult((status, body));

    // FIN-048-02: máximo de parados por modelo, sobre la página renderizada y la sesión real.
    public async Task MaximoParadosAsync()
    {
        var listado = 500;
        var escritura = () => Http(200, """{"id":"VE-28","nombre":"Vehículo académico de 28 asientos","cantidadAsientos":28,"maximoParados":8}""");
        await using var api = new ApiFalsa();
        await api.IngresarAsync("administrador");
        api.Ruta = (clave, _) => clave switch
        {
            "GET /api/autenticacion/prueba-administrador" => Http(200, """{"identificadorUsuario":"AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA","rol":"administrador"}"""),
            Listar => Http(listado, listado == 200 ? Modelos : ""),
            Guardar => escritura(),
            _ => clave.StartsWith("GET ") ? Http(200, "[]") : null
        };
        var pagina = await api.MontarAsync(typeof(Web_App.Components.Pages.Admin.AdministracionOperativa));
        Nodo? Campo(string id) => pagina.Buscar("input", "id", "parados-" + id);
        Nodo? Boton() => pagina.Buscar("button", "aria-label", "Guardar máximo de Vehículo académico de 28 asientos");
        Nodo? Formulario() => pagina.Buscar("form", "id", "form-parados-VE-28");

        True(pagina.Texto.Contains("Lugares parados por vehículo") && pagina.Texto.Contains("No se pudieron cargar los máximos de parados."), "load error is shown");
        listado = 200;
        await pagina.Clic(pagina.Boton("Reintentar máximos"));
        foreach (var (id, maximo) in new[] { ("VE-22", "0"), ("VE-28", "0"), ("VE-42", "10"), ("VE-46", "0") })
            True(Campo(id)?.Valor("value") == maximo, $"retry lists {id} with its maximum");
        True(pagina.Texto.Contains("vale para todas las salidas que usan ese modelo") && pagina.Texto.Contains("Bajarlo no cancela pasajes vendidos"), "the screen says what the number does");

        foreach (var invalido in new[] { "51", "-1", "1.5", "", "diez" })
        {
            await pagina.Cambiar(Campo("VE-28"), invalido);
            await pagina.Enviar(Formulario());
            True(api.Cantidad(Guardar) == 0 && pagina.Texto.Contains("Ingresá un número entero entre 0 y 50.") && Campo("VE-28")?.Valor("aria-invalid") == "true",
                $"«{invalido}» is rejected without a request");
        }
        foreach (var limite in new[] { 0, 50 })
        {
            var antes = api.Cantidad(Guardar);
            await pagina.Cambiar(Campo("VE-28"), limite.ToString());
            await pagina.Enviar(Formulario());
            True(api.Cantidad(Guardar) == antes + 1 && api.Pedidos[^1].Cuerpo == $"{{\"maximoParados\":{limite}}}", $"{limite} is sent");
        }

        var demora = new TaskCompletionSource<(int, string)>();
        escritura = () => demora.Task;
        var enviados = api.Cantidad(Guardar);
        await pagina.Cambiar(Campo("VE-28"), "8");
        var primero = pagina.Enviar(Formulario());
        True(Boton()?.Deshabilitado == true && pagina.Texto.Contains("Guardando…"), "saving state");
        var segundo = pagina.Enviar(Formulario());
        True(api.Cantidad(Guardar) == enviados + 1, "a double submit sends one request");
        demora.SetResult((200, """{"id":"VE-28","nombre":"Vehículo académico de 28 asientos","cantidadAsientos":28,"maximoParados":8}"""));
        await primero; await segundo;
        True(pagina.Texto.Contains("Guardado: Vehículo académico de 28 asientos. Máximo de parados: 8.") && Campo("VE-28")?.Valor("value") == "8", "success is reported");

        foreach (var (status, cuerpo, mensaje) in new[] { (409, "\"Otra escritura ganó. Reintentá.\"", "Otra escritura ganó. Reintentá."), (403, "", "La API denegó el acceso de administrador."), (401, "", "La sesión venció o no es válida. Ingresá nuevamente.") })
        {
            escritura = () => Http(status, cuerpo);
            await pagina.Cambiar(Campo("VE-28"), "9");
            await pagina.Enviar(Formulario());
            True(pagina.Texto.Contains(mensaje) && !pagina.Texto.Contains("Guardado:"), $"{status} is reported without success");
        }
        True(!api.Sesion.Estado.Autenticada, "401 discards the session");

        foreach (var rol in new[] { "pasajero", "cobrador", "vendedor" })
        {
            await using var otra = new ApiFalsa();
            await otra.IngresarAsync(rol);
            otra.Ruta = (_, _) => Http(403, "");
            var negada = await otra.MontarAsync(typeof(Web_App.Components.Pages.Admin.AdministracionOperativa));
            True(!negada.Texto.Contains("Lugares parados por vehículo") && negada.Texto.Contains("Acceso no confirmado") && otra.Cantidad(Listar) == 0,
                $"{rol} neither sees nor queries the screen");
        }
    }

    private static string RaizWeb()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !File.Exists(Path.Combine(dir.FullName, "src/Web/Web-App/Web-App/Web-App.csproj"))) dir = dir.Parent;
        return Path.Combine(dir?.FullName ?? throw new Exception("raiz no encontrada"), "src/Web/Web-App/Web-App");
    }
}

sealed class FakeSession(params RespuestaApiAdministracion[] responses) : ISesionCliente
{
    private readonly Queue<RespuestaApiAdministracion> _responses = new(responses);
    public List<(string Rol, HttpMethod Metodo, string Ruta, string? Json)> Calls { get; } = [];
    public EstadoSesion Estado => new(true, false, RolIngreso.Administrador);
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
