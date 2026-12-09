using Microsoft.AspNetCore.HttpOverrides;

namespace API_Berruti.Security.Authentication;

public static class ConfiguracionProxy
{
    // FIN-024: Railway termina HTTPS en su proxy y entrega HTTP interno con X-Forwarded-Proto.
    // Va antes de LimiteAutenticacion y UseHttpsRedirection para que vean el esquema original.
    public static IApplicationBuilder UsarProxyDeDespliegue(this IApplicationBuilder app, IHostEnvironment entorno)
    {
        // Fuera de Production nadie puede declarar HTTPS con un encabezado: LimiteAutenticacion sigue exigiendo HTTPS real.
        if (!entorno.IsProduction()) return app;
        var opciones = new ForwardedHeadersOptions
        {
            ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto
        };
        // Railway no publica IPs fijas de su proxy y el contenedor solo es alcanzable a través de él.
        opciones.KnownIPNetworks.Clear();
        opciones.KnownProxies.Clear();
        return app.UseForwardedHeaders(opciones);
    }
}
