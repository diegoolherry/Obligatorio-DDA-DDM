using Microsoft.AspNetCore.HttpOverrides;

namespace Web_App.Security;

public static class ConfiguracionProxy
{
    // FIN-027: igual que la API (FIN-024). Railway termina HTTPS en su proxy y entrega HTTP interno con X-Forwarded-Proto.
    // Va antes de HSTS, LimiteIngresoHttps, UseHttpsRedirection, antiforgery y SignalR para que vean el esquema original.
    public static IApplicationBuilder UsarProxyYSalud(this IApplicationBuilder app, IHostEnvironment entorno)
    {
        // Fuera de Production nadie puede declarar HTTPS con un encabezado: LimiteIngresoHttps sigue exigiendo HTTPS real.
        if (entorno.IsProduction())
        {
            var opciones = new ForwardedHeadersOptions
            {
                ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto
            };
            // Railway no publica IPs fijas de su proxy y el contenedor solo es alcanzable a través de él.
            opciones.KnownIPNetworks.Clear();
            opciones.KnownProxies.Clear();
            app.UseForwardedHeaders(opciones);
        }
        // Salud pública: prueba que el proceso vive, sin autenticación, redirección, API ni base de datos.
        app.Use(async (context, siguiente) =>
        {
            if (context.Request.Path == "/health" && (HttpMethods.IsGet(context.Request.Method) || HttpMethods.IsHead(context.Request.Method)))
            {
                context.Response.StatusCode = StatusCodes.Status200OK;
                context.Response.ContentType = "text/plain; charset=utf-8";
                context.Response.Headers.CacheControl = "no-store";
                if (!HttpMethods.IsHead(context.Request.Method)) await context.Response.WriteAsync("Healthy");
                return;
            }
            await siguiente(context);
        });
        return app;
    }
}
