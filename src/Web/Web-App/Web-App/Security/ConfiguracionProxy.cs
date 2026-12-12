using System.Net;
using Microsoft.AspNetCore.HttpOverrides;

namespace Web_App.Security;

public static class ConfiguracionProxy
{
    public static IApplicationBuilder UsarProxyYSalud(this IApplicationBuilder app, IConfiguration configuracion)
    {
        if (string.Equals(configuracion["ASPNETCORE_FORWARDEDHEADERS_ENABLED"], "true", StringComparison.OrdinalIgnoreCase)
            || string.Equals(configuracion["FORWARDEDHEADERS_ENABLED"], "true", StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Proxy: automatic forwarded headers are forbidden; configure explicit trusted peers.");

        ForwardedHeadersOptions opciones = new() { ForwardLimit = 1 };
        List<IPAddress> proxies = new();
        List<System.Net.IPNetwork> redes = new();
        IConfigurationSection seccionProxies = configuracion.GetSection("Proxy:KnownProxies");
        IConfigurationSection seccionRedes = configuracion.GetSection("Proxy:KnownNetworks");
        if (seccionProxies.Value != null || seccionRedes.Value != null)
            throw new InvalidOperationException("Proxy: KnownProxies and KnownNetworks must be indexed collections.");
        foreach (IConfigurationSection entrada in seccionProxies.GetChildren())
        {
            if (!IPAddress.TryParse(entrada.Value, out IPAddress? direccion)
                || direccion.Equals(IPAddress.Any) || direccion.Equals(IPAddress.IPv6Any)
                || (direccion.IsIPv4MappedToIPv6 && direccion.MapToIPv4().Equals(IPAddress.Any)))
                throw new InvalidOperationException("Proxy:KnownProxies contains an invalid or unspecified address.");
            proxies.Add(direccion);
        }
        foreach (IConfigurationSection entrada in seccionRedes.GetChildren())
        {
            if (!System.Net.IPNetwork.TryParse(entrada.Value, out System.Net.IPNetwork red) || red.PrefixLength == 0)
                throw new InvalidOperationException("Proxy:KnownNetworks contains an invalid or catch-all CIDR.");
            redes.Add(red);
        }
        if (proxies.Count > 0 || redes.Count > 0)
        {
            opciones.KnownProxies.Clear();
            opciones.KnownIPNetworks.Clear();
            foreach (IPAddress direccion in proxies) opciones.KnownProxies.Add(direccion);
            foreach (System.Net.IPNetwork red in redes) opciones.KnownIPNetworks.Add(red);
            opciones.ForwardedHeaders = ForwardedHeaders.XForwardedProto;
            // A missing transport peer must never acquire trust from headers.
            app.UseWhen(context => context.Connection.RemoteIpAddress != null,
                proxy => proxy.UseForwardedHeaders(opciones));
        }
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
