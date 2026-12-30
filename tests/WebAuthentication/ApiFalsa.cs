// API falsa por HTTP para montar componentes reales con la SesionCliente real (FIN-048-02).
using System.Net;
using System.Text;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.JSInterop;
using Web_App.Services.Authentication;

sealed record Pedido(string Clave, string? Cuerpo);

sealed class ApiFalsa : HttpMessageHandler, IAsyncDisposable
{
    public readonly List<Pedido> Pedidos = [];
    public readonly List<string> Focos = []; // referencias de los elementos que pidieron el foco
    public readonly List<string> Llamadas = []; // funciones de JavaScript invocadas
    public Func<string, string?, Task<(int Status, string Body)>?> Ruta = (_, _) => null;
    private readonly ServiceProvider _proveedor;
    private readonly AsyncServiceScope _alcance;
    public IServiceProvider Servicios => _alcance.ServiceProvider;
    public ISesionCliente Sesion => Servicios.GetRequiredService<ISesionCliente>();

    public ApiFalsa()
    {
        var services = new ServiceCollection();
        services.AddSingleton<IConfiguration>(new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["Api:BaseUrl"] = "https://api.example.invalid/" }).Build());
        services.AddLogging();
        services.AddSingleton(TimeProvider.System);
        services.AddHttpClient("Autenticacion").ConfigurePrimaryHttpMessageHandler(() => this);
        services.AddScoped<ISesionCliente, SesionCliente>();
        services.AddScoped<NavigationManager, Navegacion>();
        services.AddSingleton<IJSRuntime>(new SinNavegador(Focos, Llamadas));
        services.AddScoped<Web_App.Services.Purchase.CompraCliente>();
        services.AddScoped<Web_App.Services.Purchase.MisComprasCliente>();
        services.AddScoped<Web_App.Services.Operational.BusquedaItinerariosCliente>();
        services.AddScoped<Web_App.Services.Operational.AdministracionOperativaCliente>();
        // Por nombre: en las pruebas previas a FIN-045-03 estos servicios todavía no existían.
        foreach (var nombre in new[] { "Operational.MostradorCliente", "Operational.VentasEnCurso", "Assistant.AsistenteCliente" })
            if (typeof(ISesionCliente).Assembly.GetType("Web_App.Services." + nombre) is { } tipo) services.AddScoped(tipo);
        _proveedor = services.BuildServiceProvider();
        _alcance = _proveedor.CreateAsyncScope();
    }

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var cuerpo = request.Content is null ? null : await request.Content.ReadAsStringAsync(cancellationToken);
        var clave = $"{request.Method.Method} {request.RequestUri!.AbsolutePath}";
        Pedidos.Add(new(clave, cuerpo));
        var (status, body) = await (Ruta(clave, cuerpo) ?? Task.FromResult((404, "")));
        return new((HttpStatusCode)status) { Content = new StringContent(body, Encoding.UTF8, "application/json") };
    }

    public int Cantidad(string clave) => Pedidos.Count(p => p.Clave == clave);

    public async Task IngresarAsync(string rol, string? usuario = null)
    {
        usuario ??= new string('A', 43);
        var anterior = Ruta;
        var vence = DateTime.UtcNow.AddDays(1).ToString("yyyy-MM-dd'T'HH:mm:ss.ffffff'Z'", System.Globalization.CultureInfo.InvariantCulture);
        Ruta = (_, _) => Task.FromResult((200, $$"""{"identificadorUsuario":"{{usuario}}","rol":"{{rol}}","token":"aaa.bbb.ccc","venceEnUtc":"{{vence}}"}"""));
        var resultado = await Sesion.IngresarAsync(new() { Correo = "prueba@example.invalid", Contrasena = "ficticia-1" });
        if (!resultado.Exito) throw new InvalidOperationException("No se pudo ingresar: " + resultado.Mensaje);
        Ruta = anterior;
        Pedidos.Clear();
    }

    public async Task SalirAsync()
    {
        var anterior = Ruta;
        Ruta = (_, _) => Task.FromResult((204, ""));
        await Sesion.SalirAsync();
        Ruta = anterior;
    }

    public async Task<Pantalla> MontarAsync(Type tipo, Dictionary<string, object?>? parametros = null)
    {
        var pantalla = new Pantalla(Servicios);
        await pantalla.MontarAsync(tipo, parametros);
        return pantalla;
    }

    public new async ValueTask DisposeAsync() { await _alcance.DisposeAsync(); await _proveedor.DisposeAsync(); }

    private sealed class Navegacion : NavigationManager
    {
        public Navegacion() => Initialize("https://web.example.invalid/", "https://web.example.invalid/");
        protected override void NavigateToCore(string uri, bool forceLoad)
        {
            Uri = ToAbsoluteUri(uri).ToString();
            NotifyLocationChanged(false);
        }
    }

    private sealed class SinNavegador(List<string> focos, List<string> llamadas) : IJSRuntime
    {
        public ValueTask<TValue> InvokeAsync<TValue>(string identifier, object?[]? args)
        {
            llamadas.Add(identifier);
            if (args is [ElementReference elemento, ..]) focos.Add(elemento.Id);
            return ValueTask.FromResult<TValue>(default!);
        }
        public ValueTask<TValue> InvokeAsync<TValue>(string identifier, CancellationToken cancellationToken, object?[]? args) => ValueTask.FromResult<TValue>(default!);
    }
}
