using Web_App.Models.Authentication;
using Web_App.Models.Operational;
using Web_App.Services.Authentication;
using Web_App.Services.Operational;

try
{
    var checks = new Checks();
    await checks.RunAsync();
    await checks.MaximoParadosAsync();
    await checks.VehiculoDeRutaAsync();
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

    // FIN-049: vehículo de la ruta en /admin/catalogo, sobre la página renderizada y la sesión real.
    public async Task VehiculoDeRutaAsync()
    {
        const string Catalogo = """{"bloques":[{"id":"b1","clave":"INV","nombre":"Invierno","empresa":"Berrutti","fuenteUrl":"","rutas":[{"id":"r1","bloqueId":"b1","clave":"R-CON","familia":"F","nombre":"Con","vehiculoId":"VE-46","paradas":[{"orden":1,"paradaId":"p1","nombre":"A"},{"orden":2,"paradaId":"p2","nombre":"B"}],"salidas":[]},{"id":"r2","bloqueId":"b1","clave":"R-SIN","familia":"F","nombre":"Sin","vehiculoId":null,"paradas":[{"orden":1,"paradaId":"p1","nombre":"A"},{"orden":2,"paradaId":"p2","nombre":"B"}],"salidas":[]}]}],"feriados":[],"excepciones":[]}""";
        var vehiculos = 500;
        await using var api = new ApiFalsa();
        await api.IngresarAsync("administrador");
        api.Ruta = (clave, _) => clave switch
        {
            "GET /api/autenticacion/prueba-administrador" => Http(200, """{"identificadorUsuario":"AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA","rol":"administrador"}"""),
            "GET /api/administracion/catalogo" => Http(200, Catalogo),
            "GET /api/administracion/paradas" => Http(200, """[{"id":"p1","nombre":"A"},{"id":"p2","nombre":"B"}]"""),
            Listar => Http(vehiculos, vehiculos == 200 ? Modelos : ""),
            "PUT /api/administracion/catalogo/rutas/r1" or "PUT /api/administracion/catalogo/rutas/r2" or "POST /api/administracion/catalogo/rutas" =>
                Http(200, """{"id":"r9","bloqueId":"b1","clave":"N","familia":"F","nombre":"N","paradas":[],"salidas":[]}"""),
            _ => null
        };
        var pagina = await api.MontarAsync(typeof(Web_App.Components.Pages.Admin.AdministracionCatalogo));
        Nodo? Campo(string etiqueta, string id) => pagina.Buscar(etiqueta, "id", id);
        Nodo? Selector() => Campo("select", "ruta-vehiculo");
        Nodo Fila(string clave) => pagina.Arbol().Todos().First(n => n.Etiqueta == "li" && n.TextoCompleto().Contains(clave));
        Task Editar(string clave) => pagina.Clic(Fila(clave).Todos().First(n => n.Etiqueta == "button" && n.TextoCompleto() == "Editar"));
        Task Enviar() => pagina.Enviar(pagina.Arbol().Todos().First(n => n.Etiqueta == "form" && n.Todos().Any(h => h.Valor("id") == "ruta-clave")));
        string[] Opciones() => Selector()?.Todos().Where(n => n.Etiqueta == "option").Select(n => n.Valor("value") ?? "").ToArray() ?? [];
        string Enviado() => api.Pedidos.Last(p => p.Cuerpo != null).Cuerpo!;
        int Escrituras() => api.Pedidos.Count(p => p.Cuerpo != null);
        // La opción vacía es un único elemento estable; oculta y deshabilitada cuando la ruta ya tiene vehículo.
        bool Vacia(string texto, bool ofrecida) => Selector()?.Todos().Where(n => n.Etiqueta == "option" && n.Valor("value") == "").ToArray() is [var o]
            && o.TextoCompleto() == texto && o.Deshabilitado != ofrecida && (o.Valor("hidden") == "True") != ofrecida;

        True(pagina.Texto.Contains("No se pudo cargar la lista de vehículos.") && pagina.Texto.Contains("R-CON"), "the catalog stays usable when vehicles fail to load");
        await Editar("R-CON");
        True(Selector()?.Valor("value") == "VE-46" && Opciones().SequenceEqual(["", "VE-46"]), "without the list the current vehicle stays selected");
        await Enviar();
        True(Escrituras() == 1 && Enviado().Contains("\"vehiculoId\":\"VE-46\""), "saving without the list keeps the route vehicle");

        vehiculos = 200;
        await pagina.Clic(pagina.Boton("Reintentar vehículos"));
        True(!pagina.Texto.Contains("No se pudo cargar la lista de vehículos.") && Opciones().SequenceEqual(["", "VE-22", "VE-28", "VE-42", "VE-46"]), "retry loads the vehicles");
        True(Fila("R-CON").TextoCompleto().Contains("Vehículo académico de 46 asientos") && Fila("R-SIN").TextoCompleto().Contains("Sin vehículo asignado"), "the list shows each route vehicle or its absence");
        True(pagina.Texto.Contains("no modifica las salidas ya generadas"), "the form says generated departures do not change");

        await Editar("R-CON");
        True(Selector()?.Valor("value") == "VE-46" && Vacia("Sin vehículo asignado", ofrecida: false), "editing preselects the vehicle and offers no empty option");
        await pagina.Cambiar(Selector(), "VE-28");
        await Enviar();
        True(Enviado().Contains("\"vehiculoId\":\"VE-28\""), "editing sends the chosen vehicle");

        await Editar("R-SIN");
        True(Selector()?.Valor("value") == "" && Vacia("Sin vehículo asignado", ofrecida: true), "a route without vehicle starts empty");
        await Enviar();
        True(Enviado().Contains("\"vehiculoId\":null"), "a route without vehicle can still be edited without one");
        await Editar("R-SIN");
        await pagina.Cambiar(Selector(), "VE-42");
        await Enviar();
        True(api.Pedidos.Last(p => p.Cuerpo != null).Clave.EndsWith("/rutas/r2") && Enviado().Contains("\"vehiculoId\":\"VE-42\""), "a route without vehicle can be repaired");

        // El navegador guarda su propia selección y Blazor no reenvía un valor que no cambió: cada ruta editada (y el alta) usa
        // un select nuevo. El árbol no muestra el estado del navegador; acá se comprueba esa identidad en cada transición.
        var selectores = new List<int> { Selector()!.Componente };
        foreach (var (clave, valor) in new[] { ("R-SIN", ""), ("R-CON", "VE-46"), ("R-SIN", "") })
        {
            await Editar(clave);
            True(Selector()!.Componente != selectores[^1] && Selector()!.Valor("value") == valor, $"editing {clave} renders a new vehicle select");
            selectores.Add(Selector()!.Componente);
            await Editar(clave);
            True(Selector()!.Componente == selectores[^1], $"editing {clave} again keeps its select");
        }
        await pagina.Clic(pagina.Boton("Cancelar edición"));
        True(Selector()!.Componente != selectores[^1] && Selector()!.Valor("value") == "" && Vacia("Seleccioná un vehículo", ofrecida: true), "cancelling renders a new create select");

        await pagina.Cambiar(Campo("select", "ruta-bloque"), "b1");
        foreach (var campo in new[] { "clave", "familia", "nombre" }) await pagina.Cambiar(Campo("input", "ruta-" + campo), "N");
        foreach (var parada in new[] { "p1", "p2" })
        {
            await pagina.Cambiar(Campo("select", "ruta-parada-nueva"), parada);
            await pagina.Clic(pagina.Boton("Agregar parada"));
        }
        var antes = Escrituras();
        await Enviar();
        True(Escrituras() == antes && pagina.Texto.Contains("Elegí el vehículo."), "creating requires a vehicle");
        await pagina.Cambiar(Selector(), "VE-22");
        await Enviar();
        True(Escrituras() == antes + 1 && api.Pedidos.Last(p => p.Cuerpo != null).Clave.StartsWith("POST ") && Enviado().Contains("\"vehiculoId\":\"VE-22\""), "creating sends the vehicle");
        True(pagina.Falla is null, "the page raised no error");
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
