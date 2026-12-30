using Web_App.Components;
using Web_App.Services.Authentication;
using Web_App.Security;
using Web_App.Services.Location;
using Web_App.Services.Operational;
using Web_App.Services.Catalogo;
using Web_App.Services.Purchase;
using Web_App.Services.Abonos;
using Web_App.Services.Assistant;
using Web_App.Services.Administration;

var builder = WebApplication.CreateBuilder(args);

// Scoped: memoria aislada por circuito InteractiveServer, nunca cookie ni singleton.
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddScoped<ISesionCliente, SesionCliente>();
builder.Services.AddScoped<RegistroCliente>();
builder.Services.AddScoped<RegistroPendiente>();
builder.Services.AddScoped<RecuperacionCliente>();
builder.Services.AddScoped<AdministracionOperativaCliente>();
builder.Services.AddScoped<BusquedaItinerariosCliente>();
builder.Services.AddScoped<CatalogoCliente>();
builder.Services.AddScoped<AdministracionCatalogoCliente>();
builder.Services.AddScoped<CompraCliente>();
builder.Services.AddScoped<MisComprasCliente>();
builder.Services.AddScoped<UbicacionPasajeroCliente>();
builder.Services.AddScoped<MapaPublicoCliente>();
builder.Services.AddScoped<AbonosCliente>();
builder.Services.AddScoped<AsistenteCliente>();
builder.Services.AddScoped<UsuariosAdministracionCliente>();
builder.Services.AddScoped<AgenciasAdministracionCliente>();
builder.Services.AddScoped<MostradorCliente>();
builder.Services.AddScoped<VentasEnCurso>();
builder.Services.AddHttpClient("Autenticacion", client =>
{
    client.Timeout = TimeSpan.FromSeconds(15);
    client.MaxResponseContentBufferSize = 64 * 1024;
})
.RemoveAllLoggers()
.ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler
{
    UseCookies = false,
    AllowAutoRedirect = false
});
builder.Services.AddRazorComponents()
    .AddInteractiveServerComponents();

var app = builder.Build();
app.UsarProxyYSalud(app.Environment);

// Configure the HTTP request pipeline.
if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Error", createScopeForErrors: true);
    // The default HSTS value is 30 days. You may want to change this for production scenarios, see https://aka.ms/aspnetcore-hsts.
    app.UseHsts();
}
app.UseStatusCodePagesWithReExecute("/not-found", createScopeForStatusCodePages: true);
app.UseMiddleware<LimiteIngresoHttps>();
app.UseHttpsRedirection();

app.UseAntiforgery();

app.MapStaticAssets();
app.MapRazorComponents<App>()
    .AddInteractiveServerRenderMode();

app.Run();
