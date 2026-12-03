using Web_App.Models.Authentication;
using Web_App.Models.Operational;
using Web_App.Services.Authentication;
using Web_App.Services.Operational;

try
{
    var checks = new Checks();
    await checks.RunAsync();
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
