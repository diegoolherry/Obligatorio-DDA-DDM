using API_Berruti.Data;
using API_Berruti.Security.Authentication;
using API_Berruti.Repositories.Operational;
using API_Berruti.Services.Operational;
using API_Berruti.Repositories.Location;
using API_Berruti.Services.Location;
using API_Berruti.Repositories.Catalogo;
using API_Berruti.Services.Catalogo;
using API_Berruti.Repositories.Authentication;
using API_Berruti.Repositories.Assistant;
using API_Berruti.Services.Assistant;
using API_Berruti.Repositories.Administration;
using API_Berruti.Services.Correos;
using API_Berruti.Services.Administration;
using System.Text.Json;
using System.Text.Json.Serialization;

var builder = WebApplication.CreateBuilder(args);

// Add services to the container.

builder.Services.AddControllers().AddJsonOptions(opciones =>
{
    opciones.JsonSerializerOptions.Converters.Add(
        new JsonStringEnumConverter(JsonNamingPolicy.CamelCase, allowIntegerValues: false));
});
// Learn more about configuring OpenAPI at https://aka.ms/aspnet/openapi
builder.Services.AddOpenApi();
builder.Services.AgregarAutenticacionLocal(builder.Configuration, builder.Environment);
builder.Services.AddScoped<IParadasRepository, ParadasRepository>();
builder.Services.AddScoped<ITramosRepository, TramosRepository>();
builder.Services.AddScoped<IParadasService, ParadasService>();
builder.Services.AddScoped<ITramosService, TramosService>();
builder.Services.AddScoped<IServiciosRepository, ServiciosRepository>();
builder.Services.AddScoped<IServiciosService, ServiciosService>();
builder.Services.AddScoped<ISalidasRepository, SalidasRepository>();
builder.Services.AddScoped<ISalidasService, SalidasService>();
builder.Services.AddScoped<ITarifasRepository, TarifasRepository>();
builder.Services.AddScoped<ITarifasService, TarifasService>();
builder.Services.AddScoped<IBusquedaItinerariosRepository, BusquedaItinerariosRepository>();
builder.Services.AddScoped<IItinerariosService, ItinerariosService>();
builder.Services.AddScoped<IItinerariosPeriodoService, ItinerariosService>();
builder.Services.AddScoped<IDisponibilidadViajesRepository, DisponibilidadViajesRepository>();
builder.Services.AddScoped<IDisponibilidadViajesService, DisponibilidadViajesService>();
builder.Services.AddScoped<IIntentosCompraRepository, IntentosCompraRepository>();
builder.Services.AddScoped<IIntentosCompraService, IntentosCompraService>();
builder.Services.AddScoped<IAsientosServicioRepository, AsientosServicioRepository>();
builder.Services.AddScoped<IAsientosServicioService, AsientosServicioService>();
builder.Services.AddScoped<ICotizacionesCompraService, CotizacionesCompraService>();
builder.Services.AddScoped<IPagosRepository, PagosRepository>();
builder.Services.AddScoped<IPagosService, PagosService>();
// FIN-043: enlace de los correos simulados (Correos:UrlWeb o Correos__UrlWeb).
builder.Services.AddSingleton(ParametrosCorreos.Desde(builder.Configuration));
builder.Services.AddScoped<IConfirmacionesCompraRepository, ConfirmacionesCompraRepository>();
builder.Services.AddScoped<IConciliacionesPagoService, ConciliacionesPagoService>();
builder.Services.AddScoped<ICancelacionesIntentoRepository, CancelacionesIntentoRepository>();
builder.Services.AddScoped<ICancelacionesIntentoService, CancelacionesIntentoService>();
builder.Services.AddScoped<IIntentosPendientesRepository, IntentosPendientesRepository>();
builder.Services.AddScoped<IIntentosPendientesService, IntentosPendientesService>();
builder.Services.AddScoped<ITicketsRepository, TicketsRepository>();
builder.Services.AddScoped<ITicketsService, TicketsService>();
builder.Services.AddScoped<IComprasPasajeroRepository, ComprasPasajeroRepository>();
builder.Services.AddScoped<IComprasService, ComprasService>();
builder.Services.AddScoped<IAbonosRepository, AbonosRepository>();
builder.Services.AddScoped<IAbonosValidacionRepository, AbonosValidacionRepository>();
builder.Services.AddScoped<IValidacionesProcesadasRepository, ValidacionesProcesadasRepository>();
builder.Services.AddScoped<IAbonosService, AbonosService>();
builder.Services.AddSingleton(ParametrosCompra.Desde(builder.Configuration));
builder.Services.AddSingleton<ParametrosMercadoPago>(servicios =>
    ParametrosMercadoPago.Desde(servicios.GetRequiredService<IConfiguration>()));
builder.Services.AddHttpClient<IMercadoPagoCheckoutClient, MercadoPagoCheckoutClient>()
    .ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler { AllowAutoRedirect = false });
builder.Services.AddScoped<ICatalogoRepository, CatalogoRepository>();
builder.Services.AddScoped<ICatalogoService, CatalogoService>();
builder.Services.AddScoped<IGeneracionServiciosRepository, GeneracionServiciosRepository>();
builder.Services.AddScoped<IGeneracionServiciosService, GeneracionServiciosService>();
builder.Services.AddScoped<ICatalogoAdministracionRepository, CatalogoAdministracionRepository>();
builder.Services.AddScoped<ICatalogoAdministracionService, CatalogoAdministracionService>();
// Parámetros académicos de ubicación (appsettings.json, sección Ubicacion); valores inválidos detienen el arranque.
builder.Services.AddSingleton(ParametrosUbicacion.Desde(builder.Configuration));
builder.Services.AddScoped<IUbicacionRepository, UbicacionRepository>();
builder.Services.AddScoped<IUbicacionService, UbicacionService>();
builder.Services.AddSingleton<VigiliaBase>();
// FIN-022: asistente de IA. OpenRouter:ApiKey (user-secrets o OpenRouter__ApiKey) solo se exige al llamar al proveedor.
builder.Services.AddSingleton(ParametrosOpenRouter.Desde(builder.Configuration));
builder.Services.AddHttpClient<IOpenRouterService, OpenRouterService>();
builder.Services.AddScoped<IMensajesAsistenteRepository, MensajesAsistenteRepository>();
builder.Services.AddScoped<IAsistenteService, AsistenteService>();
builder.Services.AddScoped<IUsuariosAdministracionRepository, UsuariosAdministracionRepository>();
builder.Services.AddScoped<IUsuariosAdministracionService, UsuariosAdministracionService>();
builder.Services.AddScoped<IAgenciasRepository, AgenciasRepository>();
builder.Services.AddScoped<IAgenciasService, AgenciasService>();
builder.Services.AddScoped<IMostradorRepository, MostradorRepository>();
builder.Services.AddScoped<IMostradorService, MostradorService>();
builder.Services.AddScoped<ISeleccionCompra, IntentosCompraRepository>();
builder.Services.AddScoped<IVentasMostradorRepository, VentasMostradorRepository>();
builder.Services.AddScoped<IVentasMostradorService, VentasMostradorService>();
// EF diagnostics can include provider details; keep authentication failures sanitized.
builder.Logging.AddFilter("Microsoft.EntityFrameworkCore", LogLevel.None);

var app = builder.Build();

if (SeedDemostracion2027.SeSolicito(args))
    return await SeedDemostracion2027.EjecutarAsync(app.Services, app.Environment, args);
if (args.Contains(ReinicioLocal.Argumento))
    return await ReinicioLocal.EjecutarAsync(app.Services, builder.Configuration, app.Environment);
if (args.Contains(InicializacionDespliegue.Argumento))
    return await InicializacionDespliegue.EjecutarAsync(app.Services, builder.Configuration, app.Environment);

// El arranque normal exige una clave JWT válida (Jwt__Key, fuera de Git); el reinicio local no firma tokens.
try { ConfiguracionJwt.Leer(builder.Configuration); }
catch (InvalidOperationException error)
{
    Console.Error.WriteLine("Configuración JWT inválida: " + error.Message);
    return 2;
}

// Configure the HTTP request pipeline.
if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
}

app.UsarProxyDeDespliegue(app.Environment);
if (app.Environment.IsProduction()) app.UseMiddleware<EsperaBaseDormida>();
app.UseMiddleware<LimiteAutenticacion>();
app.UseHttpsRedirection();

app.UseAuthentication();
app.UseAuthorization();

app.MapControllers();

app.Run();
return 0;
