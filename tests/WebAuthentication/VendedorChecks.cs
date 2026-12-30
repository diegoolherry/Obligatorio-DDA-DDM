using System.Net;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Forms;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.JSInterop;
using Web_App.Models.Authentication;
using Web_App.Services.Authentication;

// FIN-045-01 (S7, S16, S17): rol Vendedor, navegación por rol, agencias, vínculo y mostrador.
static class VendedorChecks
{
    const string Id = "AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA";
    const string Jwt = "aaa.bbb.ccc";
    const string Generico = "La API no pudo completar la operación.";

    static HttpResponseMessage Json(int status, string body = "") => new((HttpStatusCode)status) { Content = new StringContent(body, Encoding.UTF8, "application/json") };

    sealed class Escenario : IAsyncDisposable
    {
        public readonly FakeHandler Transporte = new();
        public readonly List<string> Pedidos = [];
        public readonly ConfirmacionFalsa Js = new();
        public readonly ServiceProvider Proveedor;
        public readonly AsyncServiceScope Alcance;
        public Func<string, string?, Task<HttpResponseMessage>?> Ruta = (_, _) => null;
        public ISesionCliente Sesion => Alcance.ServiceProvider.GetRequiredService<ISesionCliente>();
        public TestNavigation Navegacion => (TestNavigation)Alcance.ServiceProvider.GetRequiredService<NavigationManager>();

        public Escenario()
        {
            var services = new ServiceCollection();
            services.AddSingleton<IConfiguration>(new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["Api:BaseUrl"] = "https://api.example.invalid/" }).Build());
            services.AddLogging();
            services.AddSingleton<TimeProvider>(new TestClock());
            services.AddHttpClient("Autenticacion").ConfigurePrimaryHttpMessageHandler(() => Transporte);
            services.AddScoped<ISesionCliente, SesionCliente>();
            services.AddScoped<Web_App.Services.Authentication.RegistroPendiente>();
            services.AddScoped<NavigationManager>(_ => new TestNavigation("https://web.example.invalid/"));
            services.AddSingleton<IJSRuntime>(Js);
            // Los clientes tipados de Web se registran por nombre: antes de existir, la página falla y la comprobación lo informa.
            foreach (var nombre in new[] { "Administration.UsuariosAdministracionCliente", "Administration.AgenciasAdministracionCliente", "Operational.MostradorCliente", "Assistant.AsistenteCliente",
                "Operational.VentasEnCurso", "Operational.BusquedaItinerariosCliente", "Purchase.CompraCliente" })
                if (typeof(ISesionCliente).Assembly.GetType("Web_App.Services." + nombre) is { } cliente) services.AddScoped(cliente);
            Proveedor = services.BuildServiceProvider();
            Alcance = Proveedor.CreateAsyncScope();
            Transporte.Reply = async request =>
            {
                var cuerpo = request.Content is null ? null : await request.Content.ReadAsStringAsync();
                var clave = $"{request.Method.Method} {request.RequestUri!.AbsolutePath}";
                Pedidos.Add(cuerpo is null ? clave : $"{clave} {cuerpo}");
                return await (Ruta(clave, cuerpo) ?? Task.FromResult(Json(404)));
            };
        }

        public async Task<ResultadoAutenticacion> IngresarAsync(string rol)
        {
            var anterior = Ruta;
            Ruta = (clave, cuerpo) => clave == "POST /api/autenticacion/ingreso" ? Task.FromResult(Json(200, Exito(rol))) : anterior(clave, cuerpo);
            var resultado = await Sesion.IngresarAsync(new() { Correo = "prueba@example.invalid", Contrasena = "ficticia" });
            Ruta = anterior;
            Pedidos.Clear();
            return resultado;
        }

        public async Task<Pantalla> MontarAsync(string componente, Dictionary<string, object?>? parametros = null)
        {
            var pantalla = new Pantalla(Alcance.ServiceProvider);
            var tipo = typeof(ISesionCliente).Assembly.GetType("Web_App.Components." + componente);
            if (tipo is null) return pantalla;
            try { await pantalla.MontarAsync(tipo, parametros); }
            catch (Exception e) { Console.Error.WriteLine($"  montar {componente}: {e.GetBaseException().Message}"); }
            return pantalla;
        }

        public async ValueTask DisposeAsync() { await Alcance.DisposeAsync(); await Proveedor.DisposeAsync(); }
    }

    sealed class ConfirmacionFalsa : IJSRuntime
    {
        public readonly List<string> Preguntas = [];
        public bool Respuesta = true;
        public ValueTask<TValue> InvokeAsync<TValue>(string identifier, object?[]? args) => InvokeAsync<TValue>(identifier, default, args);
        public ValueTask<TValue> InvokeAsync<TValue>(string identifier, CancellationToken cancellationToken, object?[]? args)
        {
            if (identifier != "confirm") return new(default(TValue)!);
            Preguntas.Add((string)args![0]!);
            return new((TValue)(object)Respuesta);
        }
    }

    static string Exito(string rol) => JsonSerializer.Serialize(new { identificadorUsuario = Id, rol, token = Jwt,
        venceEnUtc = new TestClock().GetUtcNow().AddDays(1).ToString("yyyy-MM-ddTHH:mm:ss.ffffff'Z'") });
    static object Usuario(string id, string correo, string? rol, string? agenciaId = null) => new { identificadorPublico = id, correo, rol, agenciaId };
    static string Lista(params object[] elementos) => JsonSerializer.Serialize(elementos);
    static object Agencia(string id, string nombre) => new { id, nombre };

    public static async Task RunAsync(Action<bool, string> check)
    {
        await Sesion(check);
        await Navegacion(check);
        await Usuarios(check);
        await RolPropio(check);
        await Reintentos(check);
        await BarraAlTerminarLaSesion(check);
        await Agencias(check);
        await Mostrador(check);
        await Mensajes(check);
    }

    static async Task Sesion(Action<bool, string> check)
    {
        foreach (var (rol, esperado) in new[] { ("vendedor", "Vendedor"), ("pasajero", "Pasajero"), ("cobrador", "Cobrador"), ("administrador", "Administrador") })
        {
            await using var e = new Escenario();
            var ingreso = await e.IngresarAsync(rol);
            check(ingreso.Exito && e.Sesion.Estado.Autenticada && e.Sesion.Estado.Rol?.ToString() == esperado, $"FIN-045 {rol} login opens a session with role {esperado}");
        }
        foreach (var (rol, destino) in new (string, string?)[] { ("vendedor", "mostrador"), ("pasajero", null), ("cobrador", null), ("administrador", null) })
        {
            await using var e = new Escenario();
            e.Ruta = (clave, _) => clave == "POST /api/autenticacion/ingreso" ? Task.FromResult(Json(200, Exito(rol))) : null;
            var login = await e.MontarAsync("Pages.Login");
            await login.Cambiar(login.Buscar("input", "id", "correo"), "prueba@example.invalid");
            await login.Cambiar(login.Buscar("input", "id", "contrasena"), "ficticia");
            await login.Enviar(login.Arbol().Todos().FirstOrDefault(n => n.Etiqueta == "form"));
            check(e.Sesion.Estado.Autenticada && e.Navegacion.Destino == destino, $"FIN-045 login as {rol} lands on {destino ?? "the login page"}");
            check((login.Boton("Comprobar acceso de administrador") is null) == (rol == "vendedor"), $"FIN-045 admin probe button for {rol}");
        }
    }

    static async Task Navegacion(Action<bool, string> check)
    {
        string[] pasajero = ["pasajero/compras", "pasajero/abonos", "pasajero/ubicacion"];
        string[] admin = ["admin/operativa", "admin/catalogo", "admin/abonos", "admin/usuarios", "admin/agencias"];
        foreach (var rol in new[] { "pasajero", "cobrador", "administrador", "vendedor" })
        {
            await using var e = new Escenario();
            await e.IngresarAsync(rol);
            var parametros = new Dictionary<string, object?> { ["Autenticada"] = true, ["EsPasajero"] = e.Sesion.Estado.EsPasajero, ["EsAdministrador"] = e.Sesion.Estado.EsAdministrador };
            var vendedor = typeof(EstadoSesion).GetProperty("EsVendedor");
            if (vendedor is not null) parametros["EsVendedor"] = vendedor.GetValue(e.Sesion.Estado);
            var menu = await e.MontarAsync("Layout.NavMenu", parametros);
            var enlaces = menu.Arbol().Todos().Select(n => n.Valor("href")).Where(h => h is not null).ToList();
            string[] esperados = ["", "itinerarios", "horarios", .. rol switch { "pasajero" => pasajero, "administrador" => [.. admin, "mostrador"], "vendedor" => ["mostrador"], _ => Array.Empty<string>() }];
            check(enlaces.SequenceEqual(esperados), $"FIN-045 navigation for {rol}: {string.Join(", ", enlaces)}");
        }
    }

    const string Vendedora = "Rol para vendedora@example.invalid";
    static string Directorio() => Lista(
        Usuario("US-00001", "vendedora@example.invalid", "Vendedor", "AG-1"),
        Usuario("US-00002", "nueva@example.invalid", "Vendedor"),
        Usuario("US-00003", "cobra@example.invalid", "Cobrador"),
        Usuario("US-00004", "sinrol@example.invalid", null));
    static string DosAgencias() => Lista(Agencia("AG-1", "Centro"), Agencia("AG-2", "Terminal"));

    static async Task Usuarios(Action<bool, string> check)
    {
        await using var e = new Escenario();
        await e.IngresarAsync("administrador");
        Func<Task<HttpResponseMessage>> escritura = () => Task.FromResult(Json(500));
        e.Ruta = (clave, _) => clave switch
        {
            "GET /api/autenticacion/prueba-administrador" => Task.FromResult(Json(200, "{\"identificadorUsuario\":\"" + Id + "\",\"rol\":\"administrador\"}")),
            "GET /api/administracion/usuarios" => Task.FromResult(Json(200, Directorio())),
            "GET /api/administracion/agencias" => Task.FromResult(Json(200, DosAgencias())),
            _ => clave.StartsWith("PUT ") ? escritura() : null
        };
        var page = await e.MontarAsync("Pages.Admin.AdministracionUsuarios");
        Nodo? Rol(string correo) => page.Buscar("select", "aria-label", "Rol para " + correo);
        Nodo? Asignar(string correo) => page.Buscar("button", "aria-label", "Asignar rol a " + correo);
        Nodo? Selector(string correo) => page.Buscar("select", "aria-label", "Agencia para " + correo);
        int Escrituras() => e.Pedidos.Count(p => p.StartsWith("PUT "));

        foreach (var (correo, rol) in new[] { ("vendedora@example.invalid", "Vendedor"), ("nueva@example.invalid", "Vendedor"), ("cobra@example.invalid", "Cobrador"), ("sinrol@example.invalid", "") })
        {
            check(Rol(correo)?.Valor("value") == rol, $"FIN-045 role selector of {correo} starts on «{rol}»");
            check(Asignar(correo)?.Deshabilitado == true, $"FIN-045 assigning the current role of {correo} is not offered");
        }
        await page.Clic(Asignar("vendedora@example.invalid"));
        check(Escrituras() == 0 && e.Js.Preguntas.Count == 0, "FIN-045 one click never changes a seller's role");
        check(page.Buscar("option", "value", "Vendedor") is not null, "FIN-045 Vendedor is an assignable role");
        check(page.Texto.Contains("Centro") && page.Texto.Contains("Sin agencia"), "FIN-045 current agency is shown by name");
        check(Selector("vendedora@example.invalid")?.Valor("value") == "AG-1" && page.Buscar("button", "aria-label", "Cambiar agencia de vendedora@example.invalid")?.Deshabilitado == true,
            "FIN-045 agency selector starts on the current agency and the same link is not offered");
        check(page.Buscar("button", "aria-label", "Vincular agencia a nueva@example.invalid")?.Deshabilitado == true && Selector("cobra@example.invalid") is null,
            "FIN-045 linking needs a chosen agency and only sellers have the control");

        // Degradar: se avisa antes de confirmar y «cancelar» no envía nada.
        e.Js.Respuesta = false;
        await page.Cambiar(Rol("vendedora@example.invalid"), "Pasajero");
        await page.Clic(Asignar("vendedora@example.invalid"));
        check(e.Js.Preguntas.LastOrDefault() is { } aviso && aviso.Contains("vínculo con la agencia «Centro»") && Escrituras() == 0,
            "FIN-045 removing the seller role warns about the agency link before confirming");
        await page.Cambiar(Rol("cobra@example.invalid"), "Pasajero");
        await page.Clic(Asignar("cobra@example.invalid"));
        check(e.Js.Preguntas.LastOrDefault() == "¿Asignar el rol Pasajero a cobra@example.invalid? La cuenta va a tener que volver a ingresar.",
            "FIN-045 the confirmation says the account has to sign in again");
        check(page.Texto.Contains("El cambio de rol cierra las sesiones de la cuenta") && !page.Texto.Contains("no se revocan") && !page.Texto.Contains("JWT"),
            "FIN-045 the page notice describes that a role change ends the sessions");
        e.Js.Respuesta = true;

        // Reemplazar con doble envío: un solo PUT, con el cuerpo del contrato.
        var espera = new TaskCompletionSource<HttpResponseMessage>();
        escritura = () => espera.Task;
        await page.Cambiar(Selector("vendedora@example.invalid"), "AG-2");
        var boton = page.Buscar("button", "aria-label", "Cambiar agencia de vendedora@example.invalid");
        page.Confirmacion = new();
        var primero = page.Clic(boton);
        var segundo = page.Clic(boton);
        check(Escrituras() == 1 && page.Buscar("button", "aria-label", "Cambiar agencia de vendedora@example.invalid")?.Deshabilitado == true
            && page.Texto.Contains("Guardando"), "FIN-045 replacing the agency blocks double submit while saving");
        espera.SetResult(Json(200, JsonSerializer.Serialize(new { usuario = Usuario("US-00001", "vendedora@example.invalid", "Vendedor", "AG-2"), cambioRealizado = true })));
        page.Confirmacion.SetResult(); page.Confirmacion = null;
        await primero; await segundo;
        check(e.Pedidos.Contains("PUT /api/administracion/usuarios/US-00001/agencia {\"agenciaId\":\"AG-2\"}") && page.Texto.Contains("Agencia vinculada."),
            "FIN-045 replace sends the agency link contract and reports success");

        escritura = () => Task.FromResult(Json(409, "{\"codigo\":\"cuentaNoVendedora\",\"mensaje\":\"La cuenta no tiene el rol Vendedor.\"}"));
        await page.Cambiar(Selector("nueva@example.invalid"), "AG-1");
        await page.Clic(page.Buscar("button", "aria-label", "Vincular agencia a nueva@example.invalid"));
        check(e.Pedidos.Contains("PUT /api/administracion/usuarios/US-00002/agencia {\"agenciaId\":\"AG-1\"}") && page.Texto.Contains("La cuenta no tiene el rol Vendedor."),
            "FIN-045 link shows the API 409 message");
        var antes = Escrituras();
        await page.Clic(page.Boton("Reintentar"));
        check(Escrituras() == antes + 1, "FIN-045 a failed link can be retried");

        escritura = () => Task.FromResult(Json(409, "{\"mensaje\":\"La asignación cambió durante otra operación. Recargá y volvé a intentar.\"}"));
        await page.Cambiar(Rol("cobra@example.invalid"), "Vendedor");
        await page.Clic(Asignar("cobra@example.invalid"));
        check(e.Pedidos.Contains("PUT /api/administracion/usuarios/US-00003/rol {\"rol\":\"Vendedor\"}")
            && page.Texto.Contains("La asignación cambió durante otra operación."), "FIN-045 role assignment shows the API 409 message");
        escritura = () => Task.FromResult(Json(409, ""));
        await page.Clic(Asignar("cobra@example.invalid"));
        check(page.Texto.Contains(Generico), "FIN-045 409 with an empty body keeps the generic message");

        // Sin agencias cargadas: la tabla sigue, con error y reintento.
        var fallaAgencias = true;
        var normal = e.Ruta;
        e.Ruta = (clave, cuerpo) => clave == "GET /api/administracion/agencias" && fallaAgencias ? Task.FromResult(Json(500)) : normal(clave, cuerpo);
        var conFalla = await e.MontarAsync("Pages.Admin.AdministracionUsuarios");
        check(conFalla.Texto.Contains("No se pudieron cargar las agencias") && conFalla.Texto.Contains("vendedora@example.invalid")
            && conFalla.Buscar("select", "aria-label", "Agencia para vendedora@example.invalid") is null, "FIN-045 agency load error is shown beside the users");
        fallaAgencias = false;
        await conFalla.Clic(conFalla.Boton("Reintentar"));
        check(conFalla.Buscar("select", "aria-label", "Agencia para vendedora@example.invalid") is not null, "FIN-045 retrying loads the agencies");
        e.Ruta = (clave, cuerpo) => clave == "GET /api/administracion/agencias" ? Task.FromResult(Json(200, "[]")) : normal(clave, cuerpo);
        var sinAgencias = await e.MontarAsync("Pages.Admin.AdministracionUsuarios");
        check(sinAgencias.ContieneMarcado("<a href=\"admin/agencias\">Creá una agencia</a>"), "FIN-045 with no agencies the seller row links to create one");
    }

    // «Reintentar» nunca envía una elección anterior: cambiar la selección descarta el intento fallido de esa cuenta.
    static async Task Reintentos(Action<bool, string> check)
    {
        await using var e = new Escenario();
        await e.IngresarAsync("administrador");
        e.Ruta = (clave, _) => clave switch
        {
            "GET /api/autenticacion/prueba-administrador" => Task.FromResult(Json(200, "{\"identificadorUsuario\":\"" + Id + "\",\"rol\":\"administrador\"}")),
            "GET /api/administracion/usuarios" => Task.FromResult(Json(200, Directorio())),
            "GET /api/administracion/agencias" => Task.FromResult(Json(200, DosAgencias())),
            _ => clave.StartsWith("PUT ") ? Task.FromResult(Json(500)) : null
        };
        var page = await e.MontarAsync("Pages.Admin.AdministracionUsuarios");
        int Escrituras() => e.Pedidos.Count(p => p.StartsWith("PUT "));
        Nodo? Agencia(string correo) => page.Buscar("select", "aria-label", "Agencia para " + correo);
        Nodo? Rol(string correo) => page.Buscar("select", "aria-label", "Rol para " + correo);

        await page.Cambiar(Agencia("nueva@example.invalid"), "AG-1");
        await page.Clic(page.Buscar("button", "aria-label", "Vincular agencia a nueva@example.invalid"));
        check(page.Texto.Contains("No se pudo vincular la agencia «Centro»") && page.Boton("Reintentar") is not null, "FIN-045 the failed link names its agency");
        await page.Cambiar(Agencia("vendedora@example.invalid"), "AG-2");
        check(page.Boton("Reintentar") is not null, "FIN-045 changing another account's agency keeps the pending retry");
        await page.Cambiar(Agencia("nueva@example.invalid"), "AG-2");
        check(page.Boton("Reintentar") is null && !page.Texto.Contains("No se pudo vincular") && Escrituras() == 1,
            "FIN-045 changing the chosen agency drops the failed attempt and its retry");

        await page.Cambiar(Rol("cobra@example.invalid"), "Pasajero");
        await page.Clic(page.Buscar("button", "aria-label", "Asignar rol a cobra@example.invalid"));
        check(page.Texto.Contains("No se pudo asignar el rol Pasajero") && page.Boton("Reintentar") is not null, "FIN-045 the failed assignment names its role");
        var antes = Escrituras();
        await page.Clic(page.Boton("Reintentar"));
        check(Escrituras() == antes + 1, "FIN-045 a failed assignment can be retried while the choice stands");
        await page.Cambiar(Rol("nueva@example.invalid"), "Pasajero");
        check(page.Boton("Reintentar") is not null, "FIN-045 changing another account's role keeps the pending retry");
        await page.Cambiar(Rol("cobra@example.invalid"), "Vendedor");
        check(page.Boton("Reintentar") is null && !page.Texto.Contains("No se pudo asignar"),
            "FIN-045 changing the chosen role drops the failed attempt and its retry");
    }

    // Con la sesión terminada, la barra superior deja de ofrecer las pantallas de administrador sin esperar a navegar.
    static async Task BarraAlTerminarLaSesion(Action<bool, string> check)
    {
        await using var e = new Escenario();
        await e.IngresarAsync("administrador");
        var cambiado = false;
        e.Ruta = (clave, _) => clave switch
        {
            "GET /api/autenticacion/prueba-administrador" => Task.FromResult(Json(200, "{\"identificadorUsuario\":\"" + Id + "\",\"rol\":\"administrador\"}")),
            "GET /api/administracion/usuarios" => Task.FromResult(cambiado ? Json(401) : Json(200, Lista(Usuario("US-00001", "yo@example.invalid", "Administrador")))),
            "GET /api/administracion/agencias" => Task.FromResult(Json(200, DosAgencias())),
            "PUT /api/administracion/usuarios/US-00001/rol" => Cambiar(),
            _ => null
        };
        Task<HttpResponseMessage> Cambiar()
        {
            cambiado = true;
            return Task.FromResult(Json(200, JsonSerializer.Serialize(new { usuario = Usuario("US-00001", "yo@example.invalid", "Pasajero"), cambioRealizado = true })));
        }
        var tipo = typeof(ISesionCliente).Assembly.GetType("Web_App.Components.Pages.Admin.AdministracionUsuarios")!;
        RenderFragment cuerpo = builder => { builder.OpenComponent(0, tipo); builder.CloseComponent(); };
        var pantalla = await e.MontarAsync("Layout.MainLayout", new() { ["Body"] = cuerpo });
        bool EnlaceDeAdministrador() => pantalla.Buscar("a", "href", "admin/usuarios") is not null;
        check(EnlaceDeAdministrador(), "FIN-045 the top bar shows the administrator links while the session lasts");
        await pantalla.Cambiar(pantalla.Buscar("select", "aria-label", "Rol para yo@example.invalid"), "Pasajero");
        await pantalla.Clic(pantalla.Buscar("button", "aria-label", "Asignar rol a yo@example.invalid"));
        check(!e.Sesion.Estado.Autenticada && !EnlaceDeAdministrador(), "FIN-045 the top bar drops the administrator links when the own role change ends the session");
    }

    // El administrador que cambia su propio rol recibe 401 en el siguiente pedido y la pantalla pide ingresar.
    static async Task RolPropio(Action<bool, string> check)
    {
        await using var e = new Escenario();
        await e.IngresarAsync("administrador");
        var cambiado = false;
        e.Ruta = (clave, _) => clave switch
        {
            "GET /api/autenticacion/prueba-administrador" => Task.FromResult(Json(200, "{\"identificadorUsuario\":\"" + Id + "\",\"rol\":\"administrador\"}")),
            "GET /api/administracion/usuarios" => Task.FromResult(cambiado ? Json(401) : Json(200, Lista(Usuario("US-00001", "yo@example.invalid", "Administrador")))),
            "GET /api/administracion/agencias" => Task.FromResult(Json(200, DosAgencias())),
            "PUT /api/administracion/usuarios/US-00001/rol" => Cambiar(),
            _ => null
        };
        Task<HttpResponseMessage> Cambiar()
        {
            cambiado = true;
            return Task.FromResult(Json(200, JsonSerializer.Serialize(new { usuario = Usuario("US-00001", "yo@example.invalid", "Pasajero"), cambioRealizado = true })));
        }
        var page = await e.MontarAsync("Pages.Admin.AdministracionUsuarios");
        await page.Cambiar(page.Buscar("select", "aria-label", "Rol para yo@example.invalid"), "Pasajero");
        await page.Clic(page.Buscar("button", "aria-label", "Asignar rol a yo@example.invalid"));
        check(!e.Sesion.Estado.Autenticada && page.Texto.Contains("Necesitás ingresar"), "FIN-045 changing the own role ends in asking to sign in again");
    }

    static async Task Agencias(Action<bool, string> check)
    {
        foreach (var rol in new string?[] { null, "vendedor", "pasajero" })
        {
            await using var x = new Escenario();
            if (rol is not null) await x.IngresarAsync(rol);
            x.Ruta = (_, _) => Task.FromResult(Json(403));
            var denegada = await x.MontarAsync("Pages.Admin.AdministracionAgencias");
            check(denegada.Texto.Contains(rol is null ? "Necesitás ingresar" : "Acceso no confirmado") && denegada.Buscar("input", "id", "nombre-agencia") is null
                && !x.Pedidos.Any(p => p.Contains("/agencias")), $"FIN-045 agencies page is closed for {rol ?? "anonymous"}");
        }

        await using var e = new Escenario();
        await e.IngresarAsync("administrador");
        var lista = "[]";
        Func<Task<HttpResponseMessage>> escritura = () => Task.FromResult(Json(500));
        e.Ruta = (clave, _) => clave switch
        {
            "GET /api/autenticacion/prueba-administrador" => Task.FromResult(Json(200, "{\"identificadorUsuario\":\"" + Id + "\",\"rol\":\"administrador\"}")),
            "GET /api/administracion/agencias" => Task.FromResult(Json(200, lista)),
            _ => clave.StartsWith("PUT ") || clave.StartsWith("POST ") ? escritura() : null
        };
        var page = await e.MontarAsync("Pages.Admin.AdministracionAgencias");
        Nodo? Formulario(string idCampo) => page.Arbol().Todos().FirstOrDefault(n => n.Etiqueta == "form" && n.Todos().Any(h => h.Valor("id") == idCampo));
        int Escrituras() => e.Pedidos.Count(p => p.StartsWith("PUT ") || p.StartsWith("POST "));
        check(page.Texto.Contains("Todavía no hay agencias."), "FIN-045 agencies empty state");
        check(page.ContieneMarcado("<label for=\"nombre-agencia\">Nombre</label>"), "FIN-045 agency name field has a label");

        await page.Enviar(Formulario("nombre-agencia"));
        check(Escrituras() == 0 && page.Texto.Contains("Ingresá el nombre."), "FIN-045 empty agency name is not sent");
        await page.Cambiar(page.Buscar("input", "id", "nombre-agencia"), new string('a', 101));
        await page.Enviar(Formulario("nombre-agencia"));
        check(Escrituras() == 0, "FIN-045 a 101 character name is not sent");

        var espera = new TaskCompletionSource<HttpResponseMessage>();
        escritura = () => espera.Task;
        await page.Cambiar(page.Buscar("input", "id", "nombre-agencia"), "Centro");
        var primero = page.Enviar(Formulario("nombre-agencia"));
        var segundo = page.Enviar(Formulario("nombre-agencia"));
        check(Escrituras() == 1 && page.Boton("Guardando…")?.Deshabilitado == true, "FIN-045 creating blocks double submit while saving");
        lista = Lista(Agencia("AG-1", "Centro"));
        espera.SetResult(Json(201, JsonSerializer.Serialize(Agencia("AG-1", "Centro"))));
        await primero; await segundo;
        check(e.Pedidos.Contains("POST /api/administracion/agencias {\"nombre\":\"Centro\"}") && page.Texto.Contains("Agencia creada.")
            && page.Buscar("input", "id", "nombre-agencia")?.Valor("value") is null or "", "FIN-045 create sends the contract, reports success and clears the field");

        escritura = () => Task.FromResult(Json(409, "{\"codigo\":\"agenciaNombreRepetido\",\"mensaje\":\"Ya existe una agencia con ese nombre.\"}"));
        await page.Cambiar(page.Buscar("input", "id", "nombre-agencia"), "centro");
        await page.Enviar(Formulario("nombre-agencia"));
        check(page.Texto.Contains("Ya existe una agencia con ese nombre.") && page.Buscar("input", "id", "nombre-agencia")?.Valor("value") == "centro",
            "FIN-045 repeated name shows the API message and keeps what was typed");

        await page.Clic(page.Buscar("button", "aria-label", "Renombrar Centro"));
        check(page.Buscar("input", "id", "renombrar-AG-1")?.Valor("value") == "Centro" && page.Buscar("label", "for", "renombrar-AG-1") is not null,
            "FIN-045 renaming starts on the current name with a label");
        escritura = () => Task.FromResult(Json(200, JsonSerializer.Serialize(Agencia("AG-1", "Terminal"))));
        lista = Lista(Agencia("AG-1", "Terminal"));
        await page.Cambiar(page.Buscar("input", "id", "renombrar-AG-1"), "Terminal");
        await page.Enviar(Formulario("renombrar-AG-1"));
        check(e.Pedidos.Contains("PUT /api/administracion/agencias/AG-1 {\"nombre\":\"Terminal\"}") && page.Texto.Contains("Agencia renombrada.")
            && page.Buscar("button", "aria-label", "Renombrar Terminal") is not null, "FIN-045 rename sends the contract and refreshes the list");

        var falla = true;
        var normal = e.Ruta;
        e.Ruta = (clave, cuerpo) => clave == "GET /api/administracion/agencias" && falla ? Task.FromResult(Json(500)) : normal(clave, cuerpo);
        var conFalla = await e.MontarAsync("Pages.Admin.AdministracionAgencias");
        check(conFalla.Texto.Contains("No se pudieron cargar las agencias"), "FIN-045 agencies load error state");
        falla = false;
        await conFalla.Clic(conFalla.Boton("Reintentar"));
        check(conFalla.Texto.Contains("Terminal"), "FIN-045 agencies load can be retried");
    }

    static async Task Mostrador(Action<bool, string> check)
    {
        // FIN-045-03: la administración ahora entra a reimprimir (tests/WebCounter); los demás siguen afuera.
        foreach (var rol in new string?[] { null, "cobrador", "pasajero" })
        {
            await using var x = new Escenario();
            if (rol is not null) await x.IngresarAsync(rol);
            var cerrada = await x.MontarAsync("Pages.Vendedor.Mostrador");
            check(cerrada.Texto.Contains(rol is null ? "Necesitás ingresar" : "Solo para vendedores") && x.Pedidos.Count == 0,
                $"FIN-045 counter page is closed for {rol ?? "anonymous"} without calling the API");
        }
        await using var e = new Escenario();
        await e.IngresarAsync("vendedor");
        Func<HttpResponseMessage> respuesta = () => Json(403, "{\"codigo\":\"vendedorSinAgencia\",\"mensaje\":\"La cuenta no tiene una agencia asignada. Pedísela al administrador.\"}");
        e.Ruta = (clave, _) => clave == "GET /api/mostrador/agencia" ? Task.FromResult(respuesta()) : null;
        var page = await e.MontarAsync("Pages.Vendedor.Mostrador");
        check(page.Texto.Contains("La cuenta no tiene una agencia asignada. Pedísela al administrador.") && e.Sesion.Estado.Autenticada,
            "FIN-045 a seller without agency sees the API message");
        respuesta = () => Json(200, JsonSerializer.Serialize(Agencia("AG-2", "Terminal")));
        await page.Clic(page.Boton("Reintentar"));
        check(page.Texto.Contains("Terminal") && e.Pedidos.Count(p => p == "GET /api/mostrador/agencia") == 2, "FIN-045 retrying shows the seller's agency");
        respuesta = () => Json(403, "{\"codigo\":\"vendedorNoAutorizado\",\"mensaje\":\"La cuenta no puede operar en el mostrador.\"}");
        var revocada = await e.MontarAsync("Pages.Vendedor.Mostrador");
        check(revocada.Texto.Contains("La cuenta no puede operar en el mostrador.") && !revocada.Texto.Contains("Terminal"), "FIN-045 a revoked seller sees the API message");
        respuesta = () => Json(403, "{\"codigo\":\"otro\",\"mensaje\":\"detalle interno\"}");
        var otra = await e.MontarAsync("Pages.Vendedor.Mostrador");
        check(!otra.Texto.Contains("detalle interno") && otra.Texto.Contains("La API denegó el acceso a esta operación."), "FIN-045 an unknown 403 body is not shown");
        respuesta = () => Json(200, "no es json");
        check((await e.MontarAsync("Pages.Vendedor.Mostrador")).Texto.Contains("La respuesta de la API no tiene el formato esperado."), "FIN-045 malformed agency response is reported");
        respuesta = () => Json(401);
        var vencida = await e.MontarAsync("Pages.Vendedor.Mostrador");
        check(!e.Sesion.Estado.Autenticada && vencida.Texto.Contains("Necesitás ingresar"), "FIN-045 a 401 closes the session and asks to sign in");
    }

    static async Task Mensajes(Action<bool, string> check)
    {
        await using var e = new Escenario();
        await e.IngresarAsync("administrador");
        foreach (var (status, body, media, motivo) in new (int, string, string, string?)[]
        {
            (409, "{\"codigo\":\"x\",\"mensaje\":\"  Motivo claro.  \"}", "application/json", "Motivo claro."),
            (409, "{\"mensaje\":\"" + new string('x', 500) + "\"}", "application/json", new string('x', 300)),
            (409, "", "application/json", null),
            (409, "{\"mensaje\":5}", "application/json", null),
            (409, "{\"title\":\"Conflict\",\"status\":409}", "application/problem+json", null),
            (409, "[\"a\"]", "application/json", null),
            (409, "{no es json", "application/json", null),
            (400, "{\"mensaje\":\"otro estado\"}", "application/json", null),
            (500, "{\"mensaje\":\"interno\"}", "application/json", null),
        })
        {
            e.Ruta = (_, _) => Task.FromResult(new HttpResponseMessage((HttpStatusCode)status) { Content = new StringContent(body, Encoding.UTF8, media) });
            var r = await e.Sesion.SolicitarAdministradorAsync(HttpMethod.Get, "api/x");
            check(!r.Exito && r.Mensaje == Generico && r.MotivoApi == motivo, $"FIN-045 API reason for {status} «{(body.Length > 40 ? body[..40] : body)}»");
        }
    }
}
