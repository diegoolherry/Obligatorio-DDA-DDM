using Web_App.Models.Abonos;
using Web_App.Models.Authentication;
using Web_App.Models.Operational;
using Web_App.Services.Abonos;
using Web_App.Services.Authentication;

try
{
    if (args.Length == 1 && args[0] == "--dump-qr")
    {
        // Matriz en texto (0/1) para compararla fuera del repositorio con un generador y un lector de terceros.
        var qr = CodigoQr.Codificar(Environment.GetEnvironmentVariable("QR_TEXTO") ?? "");
        Console.WriteLine($"{qr.Version} {qr.Mascara}");
        for (var y = 0; y < qr.Tamano; y++) Console.WriteLine(string.Concat(Enumerable.Range(0, qr.Tamano).Select(x => qr[x, y] ? '1' : '0')));
        return 0;
    }
    var checks = new Checks();
    await checks.RunAsync();
    Console.WriteLine($"{checks.Count}/{checks.Count} Web abono checks passed.");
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
    private static RespuestaApiAdministracion R(bool ok, int? st, string? body, string msg, string? motivo = null) => new(ok, st, body, msg, motivo);
    private void True(bool value, string name) { if (!value) throw new Exception(name); Count++; }

    private const string Asignacion = """{"id":"AS-1","correoPasajero":"p@x.test","origen":{"id":"P1","nombre":"Ombues"},"destino":{"id":"P3","nombre":"Colonia"},"mes":"2026-12","vigenteDesde":"2026-12-01","vigenteHasta":"2026-12-31","generacion":1,"suspendida":false,"abonos":[{"id":"A1","orden":1,"origen":{"id":"P1","nombre":"Ombues"},"destino":{"id":"P2","nombre":"Radial"},"iniciales":20,"saldo":20,"estado":"activo"},{"id":"A2","orden":2,"origen":{"id":"P2","nombre":"Radial"},"destino":{"id":"P3","nombre":"Colonia"},"iniciales":20,"saldo":20,"estado":"activo"}]}""";

    public async Task RunAsync()
    {
        // --- Cliente: rutas, metodos, cuerpos y rol ---
        var s = new FakeSession(R(true, 201, Asignacion, "ok"));
        var c = new AbonosCliente(s);
        var r = await c.AsignarAsync(new() { CorreoPasajero = "p@x.test", OrigenId = "P1", DestinoId = "P3", TramoIds = ["T1", "T2"], Mes = "2026-12", Unidades = 20 });
        True(r.Exito, "asignar exitoso");
        Equal(2, r.Datos!.Abonos.Count, "dos abonos devueltos");
        Equal(20, r.Datos.Abonos[1].Saldo, "saldo del dto");
        Equal(EstadoAbono.Activo, r.Datos.Abonos[0].Estado, "estado camelCase");
        Equal("admin POST api/administracion/abonos/asignaciones", s.Calls[0].Rol + " " + s.Calls[0].Metodo + " " + s.Calls[0].Ruta, "ruta de asignar");
        True(s.Calls[0].Json!.Contains("\"tramoIds\":[\"T1\",\"T2\"]") && s.Calls[0].Json!.Contains("\"unidades\":20"), "cuerpo de asignar");

        s = new FakeSession(new(true, 201, Asignacion, "ok"), new(true, 200, Asignacion, "ok"), new(true, 200, "[" + Asignacion + "]", "ok"), new(true, 200, "[]", "ok"));
        c = new AbonosCliente(s);
        await c.RenovarAsync("AS 1", new() { Mes = "2027-01", Unidades = 10 });
        Equal("api/administracion/abonos/asignaciones/AS%201/renovar", s.Calls[0].Ruta, "ruta de renovar");
        Equal("{\"mes\":\"2027-01\",\"unidades\":10}", s.Calls[0].Json, "cuerpo de renovar");
        await c.SuspenderAsync("AS-1");
        Equal("api/administracion/abonos/asignaciones/AS-1/suspender", s.Calls[1].Ruta, "ruta de suspender");
        Equal(null, s.Calls[1].Json, "suspender sin cuerpo");
        await c.ListarAsignacionesAsync("a+b@x.test");
        Equal("api/administracion/abonos/asignaciones?correoPasajero=a%2Bb%40x.test", s.Calls[2].Ruta, "correo escapado");
        await c.ListarOpcionesAsync("P1", "P3", "2026-12");
        Equal("api/administracion/abonos/opciones-itinerario?origenId=P1&destinoId=P3&mes=2026-12", s.Calls[3].Ruta, "ruta de opciones");

        // --- Pasajero: rol neutral y contrato ---
        var lista = """{"conjuntos":[{"asignacionId":"AS-1","origen":{"id":"P1","nombre":"O"},"destino":{"id":"P3","nombre":"C"},"mes":"2026-12","vigenteDesde":"2026-12-01","vigenteHasta":"2026-12-31","suspendido":false,"abonos":[{"id":"A1","orden":1,"origen":{"nombre":"O"},"destino":{"nombre":"R"},"vigenteDesde":"2026-12-01","vigenteHasta":"2026-12-31","iniciales":20,"saldo":14,"estado":"suspendido","qrOpaco":null,"motivoQrOculto":"Suspendido."}]}]}""";
        s = new FakeSession(R(true, 200, lista, "ok"));
        var mis = await new AbonosCliente(s).ListarMisAbonosAsync();
        Equal("auth GET api/abonos", s.Calls[0].Rol + " " + s.Calls[0].Metodo + " " + s.Calls[0].Ruta, "mis abonos usa sesion autenticada");
        Equal(14, mis.Datos!.Conjuntos[0].Abonos[0].Saldo, "saldo de la API");
        Equal(null, mis.Datos.Conjuntos[0].Abonos[0].QrOpaco, "sin QR si no esta activo");

        // --- Nunca se supone un exito ---
        foreach (var (resp, nombre) in new (RespuestaApiAdministracion, string)[]
        {
            (new(false, null, null, "sin red"), "sin respuesta"),
            (new(false, 500, null, "fallo"), "5xx"),
            (new(true, 201, "", "ok"), "2xx vacio"),
            (new(true, 201, "{no es json", "ok"), "2xx ilegible"),
        })
        {
            var rr = await new AbonosCliente(new FakeSession(resp)).AsignarAsync(new());
            True(!rr.Exito && rr.Datos is null && rr.Incierto, "escritura incierta: " + nombre);
        }
        var lectura = await new AbonosCliente(new FakeSession(R(false, 500, null, "fallo"))).ListarMisAbonosAsync();
        True(!lectura.Exito && !lectura.Incierto, "una lectura fallida no es incierta");
        var dup = await new AbonosCliente(new FakeSession(R(false, 409, null, "x", "Ya tiene ese itinerario."))).AsignarAsync(new());
        True(!dup.Incierto && dup.Error == "Ya tiene ese itinerario." && dup.EstadoHttp == 409, "409 muestra el motivo y no es incierto");
        var estadoRaro = await new AbonosCliente(new FakeSession(R(true, 200, lista.Replace("\"suspendido\",\"qrOpaco", "\"otro\",\"qrOpaco"), "ok"))).ListarMisAbonosAsync();
        True(!estadoRaro.Exito, "estado desconocido no se acepta");

        // --- Meses (hora de Uruguay) ---
        var reloj = new Reloj(new DateTimeOffset(2026, 12, 1, 2, 30, 0, TimeSpan.Zero)); // 30/11 23:30 en Uruguay
        Equal("2026-11", MesesAbono.Disponibles(reloj)[0], "el mes en curso sigue siendo noviembre antes de la medianoche de Uruguay");
        // FIN-036: la fecha por defecto de la búsqueda es hoy en Uruguay aunque el servidor esté en UTC.
        Equal(new DateOnly(2026, 11, 30), MesesAbono.HoyUruguay(reloj), "02:30 UTC del 1/12 sigue siendo 30/11 en Uruguay");
        Equal(new DateOnly(2026, 12, 13), MesesAbono.HoyUruguay(new Reloj(new DateTimeOffset(2026, 12, 14, 2, 59, 0, TimeSpan.Zero))), "23:59 del 13/12 en Uruguay");
        Equal(new DateOnly(2026, 12, 14), MesesAbono.HoyUruguay(new Reloj(new DateTimeOffset(2026, 12, 14, 3, 0, 0, TimeSpan.Zero))), "00:00 del 14/12 en Uruguay");
        var buscar = File.ReadAllText(Path.Combine(Directory.GetCurrentDirectory(), "src", "Web", "Web-App", "Web-App", "Components", "Pages", "BuscarItinerario.razor"));
        True(buscar.Contains("Form.Fecha = MesesAbono.HoyUruguay(Reloj);") && !buscar.Contains("GetLocalNow"), "la página de búsqueda usa hoy en Uruguay y no la zona del servidor");
        Equal(13, MesesAbono.Disponibles(reloj).Count, "trece meses");
        Equal("2027-11", MesesAbono.Disponibles(reloj)[12], "ultimo mes");
        Equal("2027-12", MesesAbono.Disponibles(new Reloj(new DateTimeOffset(2026, 12, 1, 3, 0, 0, TimeSpan.Zero)))[12], "diciembre de 2027 disponible desde diciembre de 2026 en Uruguay");
        var meses2027 = MesesAbono.Disponibles(new Reloj(new DateTimeOffset(2026, 12, 1, 3, 0, 0, TimeSpan.Zero)));
        True(Enumerable.Range(1, 12).All(i => meses2027[i] == new DateOnly(2027, i, 1).ToString("yyyy-MM")), "los doce meses de 2027 aparecen desde diciembre de 2026");
        Equal("2028-01", MesesAbono.Disponibles(new Reloj(new DateTimeOffset(2027, 12, 1, 3, 0, 0, TimeSpan.Zero)))[1], "el selector de trece meses cruza el cambio de año");
        True(MesesAbono.EsActualOFuturo("2026-11", reloj) && !MesesAbono.EsActualOFuturo("2026-10", reloj) && !MesesAbono.EsActualOFuturo("2026-13", reloj) && !MesesAbono.EsActualOFuturo(null, reloj), "mes actual o futuro");
        Equal((new DateOnly(2028, 2, 1), new DateOnly(2028, 2, 29)), MesesAbono.Vigencia("2028-02"), "vigencia de febrero bisiesto");
        Equal("Diciembre 2026", MesesAbono.Etiqueta("2026-12"), "etiqueta");

        // --- Formularios ---
        var f = new Web_App.Components.Abonos.FormularioAsignacion(reloj) { OrigenId = "P1", DestinoId = "P1", Mes = "2026-10", Unidades = 0, CorreoPasajero = "a" };
        var errores = new List<System.ComponentModel.DataAnnotations.ValidationResult>();
        System.ComponentModel.DataAnnotations.Validator.TryValidateObject(f, new(f), errores, true);
        errores.AddRange(f.Validate(new(f)));
        True(errores.Any(e => e.ErrorMessage!.Contains("distintos")) && errores.Any(e => e.ErrorMessage!.Contains("mes actual")) && errores.Any(e => e.ErrorMessage!.Contains("1 y 60")), "errores por campo del formulario");

        // --- QR: la matriz se decodifica a la misma cadena con un lector aparte del codificador ---
        foreach (var texto in new[] { new string('a', 64), "0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef", "x", string.Concat(Enumerable.Repeat("Berrutti-", 8)) })
        {
            var qr = CodigoQr.Codificar(texto);
            Equal(texto, LectorQr.Leer(qr), $"QR v{qr.Version} se lee de vuelta ({texto.Length} bytes)");
        }
        Equal(4, CodigoQr.Codificar(new string('a', 64)).Version, "64 bytes caben en la version 4-L");
        True(CodigoQr.Codificar("x").CaminoSvg().StartsWith("M"), "camino SVG");
        try { CodigoQr.Codificar(new string('a', 300)); throw new Exception("debia rechazar el texto largo"); } catch (ArgumentException) { Count++; }
    }
}

sealed class Reloj(DateTimeOffset ahora) : TimeProvider { public override DateTimeOffset GetUtcNow() => ahora; }

// Lector minimo de QR (versiones de un solo bloque, nivel L, modo byte): lee el formato, quita la mascara, recorre el zigzag,
// comprueba el sindrome Reed-Solomon y decodifica el texto.
static class LectorQr
{
    public static string Leer(CodigoQr qr)
    {
        var n = qr.Tamano;
        var formato = 0;
        for (var i = 0; i < 15; i++) formato |= (i < 8 ? (qr[n - 1 - i, 8] ? 1 : 0) : (qr[8, n - 15 + i] ? 1 : 0)) << i;
        formato ^= 0x5412;
        if ((formato >> 13) != 0b01) throw new Exception("formato: nivel distinto de L");
        var v = formato >> 10;
        for (var i = 0; i < 10; i++) v = (v << 1) ^ ((v >> 9) * 0x537);
        if ((((formato >> 10) << 10) | v) != formato) throw new Exception("formato: BCH invalido");
        var mascara = (formato >> 10) & 7;
        if (mascara != qr.Mascara) throw new Exception("formato: mascara no coincide");

        var funcion = new bool[n, n];
        void Marcar(int x0, int y0, int x1, int y1) { for (var y = Math.Max(0, y0); y <= Math.Min(n - 1, y1); y++) for (var x = Math.Max(0, x0); x <= Math.Min(n - 1, x1); x++) funcion[y, x] = true; }
        Marcar(0, 0, 8, 8); Marcar(n - 8, 0, n - 1, 8); Marcar(0, n - 8, 8, n - 1); Marcar(6, 0, 6, n - 1); Marcar(0, 6, n - 1, 6);
        if (qr.Version >= 2)
        {
            var cant = qr.Version / 7 + 2; var paso = (qr.Version * 8 + cant * 3 + 5) / (cant * 4 - 4) * 2;
            var pos = new int[cant]; pos[0] = 6; for (int i = cant - 1, p = n - 7; i >= 1; i--, p -= paso) pos[i] = p;
            for (var i = 0; i < cant; i++) for (var j = 0; j < cant; j++)
                if (!((i == 0 && j == 0) || (i == 0 && j == cant - 1) || (i == cant - 1 && j == 0))) Marcar(pos[i] - 2, pos[j] - 2, pos[i] + 2, pos[j] + 2);
        }
        var bits = new List<bool>();
        for (var derecha = n - 1; derecha >= 1; derecha -= 2)
        {
            if (derecha == 6) derecha = 5;
            for (var vert = 0; vert < n; vert++)
                for (var j = 0; j < 2; j++)
                {
                    var x = derecha - j; var y = ((derecha + 1) & 2) == 0 ? n - 1 - vert : vert;
                    if (funcion[y, x]) continue;
                    var inv = mascara switch { 0 => (x + y) % 2 == 0, 1 => y % 2 == 0, 2 => x % 3 == 0, 3 => (x + y) % 3 == 0, 4 => (x / 3 + y / 2) % 2 == 0, 5 => x * y % 2 + x * y % 3 == 0, 6 => (x * y % 2 + x * y % 3) % 2 == 0, _ => ((x + y) % 2 + x * y % 3) % 2 == 0 };
                    bits.Add(qr[x, y] ^ inv);
                }
        }
        var bytes = new byte[bits.Count / 8];
        for (var i = 0; i < bytes.Length; i++) for (var b = 0; b < 8; b++) if (bits[i * 8 + b]) bytes[i] |= (byte)(0x80 >> b);
        var ecc = new[] { 7, 10, 15, 20, 26 }[qr.Version - 1];
        if (!Sindrome(bytes, ecc)) throw new Exception("Reed-Solomon: el mensaje no es un codigo valido");
        var datos = bytes[..(bytes.Length - ecc)];
        int Campo(int desde, int cantidad) { var t = 0; for (var i = 0; i < cantidad; i++) t = (t << 1) | ((datos[(desde + i) / 8] >> (7 - (desde + i) % 8)) & 1); return t; }
        if (Campo(0, 4) != 0b0100) throw new Exception("modo distinto de byte");
        var largo = Campo(4, 8);
        var salida = new byte[largo];
        for (var i = 0; i < largo; i++) salida[i] = (byte)Campo(12 + i * 8, 8);
        return System.Text.Encoding.UTF8.GetString(salida);
    }

    // El polinomio mensaje+ECC debe anularse en alfa^0..alfa^(ecc-1).
    private static bool Sindrome(byte[] palabra, int ecc)
    {
        var exp = new int[512]; var log = new int[256]; var x = 1;
        for (var i = 0; i < 255; i++) { exp[i] = x; log[x] = i; x <<= 1; if (x >= 256) x ^= 0x11D; }
        for (var i = 255; i < 512; i++) exp[i] = exp[i - 255];
        for (var k = 0; k < ecc; k++)
        {
            var acc = 0;
            foreach (var b in palabra) acc = (acc == 0 ? 0 : exp[log[acc] + k]) ^ b;
            if (acc != 0) return false;
        }
        return true;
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
