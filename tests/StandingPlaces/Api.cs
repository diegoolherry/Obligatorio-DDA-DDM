using System.Diagnostics;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text.Json;

sealed class Api : IDisposable
{
    private readonly Process _proceso;
    private readonly HttpClient _http;
    private TcpListener? _trampa;
    private int _llamadasExternas;

    // Intentos del API de salir a la red (FIN-047): todos terminan en la trampa local.
    public int LlamadasExternas => Volatile.Read(ref _llamadasExternas);
    public void OlvidarLlamadas() => Volatile.Write(ref _llamadasExternas, 0);

    private Api(Process proceso, int puerto)
    {
        _proceso = proceso;
        _http = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false })
        { BaseAddress = new Uri($"http://127.0.0.1:{puerto}"), Timeout = TimeSpan.FromSeconds(60) };
        // Production confía en el esquema que declara el proxy (ConfiguracionProxy).
        _http.DefaultRequestHeaders.Add("X-Forwarded-Proto", "https");
    }

    public static async Task<Api> IniciarAsync(string conexion)
    {
        var escucha = new TcpListener(IPAddress.Loopback, 0);
        escucha.Start();
        var puerto = ((IPEndPoint)escucha.LocalEndpoint).Port;
        escucha.Stop();
        var carpeta = AppContext.BaseDirectory;
        var inicio = new ProcessStartInfo("dotnet", $"\"{Path.Combine(carpeta, "API-Berruti.dll")}\" --urls http://127.0.0.1:{puerto}")
        { WorkingDirectory = carpeta, UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true };
        inicio.Environment["ASPNETCORE_ENVIRONMENT"] = "Production";
        inicio.Environment["ConnectionStrings__Berruti"] = conexion;
        inicio.Environment["Jwt__Key"] = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
        // Credencial ficticia: los controladores de pago la exigen para construirse y ningún pedido de esta suite sale a la red.
        inicio.Environment["MercadoPago__AccessToken"] = "sin-proveedor-en-esta-suite";
        inicio.Environment["MercadoPago__TestCredentialOriginConfirmed"] = "true";
        inicio.Environment["MercadoPago__ExpectedSellerId"] = "1";
        inicio.Environment["MercadoPago__ExpectedSiteId"] = "MLU";
        var trampa = new TcpListener(IPAddress.Loopback, 0);
        trampa.Start();
        var proxy = $"http://127.0.0.1:{((IPEndPoint)trampa.LocalEndpoint).Port}";
        inicio.Environment["HTTPS_PROXY"] = proxy;
        inicio.Environment["HTTP_PROXY"] = proxy;
        var proceso = Process.Start(inicio)!;
        proceso.OutputDataReceived += (_, _) => { };
        proceso.ErrorDataReceived += (_, _) => { };
        proceso.BeginOutputReadLine();
        proceso.BeginErrorReadLine();
        var api = new Api(proceso, puerto) { _trampa = trampa };
        _ = api.AtenderTrampaAsync();
        for (var intento = 0; intento < 100; intento++)
        {
            if (proceso.HasExited) throw new InvalidOperationException($"El API terminó al arrancar ({proceso.ExitCode}).");
            try { using var _ = await api._http.GetAsync("/api/autenticacion/identidad"); return api; }
            catch (HttpRequestException) { await Task.Delay(200); }
        }
        api.Dispose();
        throw new InvalidOperationException("El API no respondió.");
    }

    private async Task AtenderTrampaAsync()
    {
        try
        {
            while (true)
            {
                using var conexion = await _trampa!.AcceptTcpClientAsync();
                Interlocked.Increment(ref _llamadasExternas);
            }
        }
        catch (Exception e) when (e is SocketException or ObjectDisposedException) { }
    }

    public async Task<(int Estado, string Cuerpo)> EnviarAsync(HttpMethod metodo, string ruta, string? token, object? cuerpo = null)
    {
        using var solicitud = new HttpRequestMessage(metodo, ruta);
        if (token is not null) solicitud.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        if (cuerpo is not null && metodo != HttpMethod.Get) solicitud.Content = JsonContent.Create(cuerpo);
        using var respuesta = await _http.SendAsync(solicitud);
        return ((int)respuesta.StatusCode, await respuesta.Content.ReadAsStringAsync());
    }

    public async Task<string> IngresarAsync(string correo, string contrasena)
    {
        var (estado, cuerpo) = await EnviarAsync(HttpMethod.Post, "/api/autenticacion/ingreso", null, new { correo, contrasena });
        if (estado != 200) throw new InvalidOperationException($"Ingreso de prueba rechazado ({estado}).");
        return JsonDocument.Parse(cuerpo).RootElement.GetProperty("token").GetString()!;
    }

    public void Dispose()
    {
        if (!_proceso.HasExited) _proceso.Kill(entireProcessTree: true);
        _proceso.Dispose();
        _http.Dispose();
        _trampa?.Stop();
    }
}
