namespace Web_App.Security;

public class LimiteIngresoHttps
{
    private readonly RequestDelegate _next;

    public LimiteIngresoHttps(RequestDelegate next)
    {
        _next = next;
    }

    public async Task InvokeAsync(HttpContext context)
    {
        var path = context.Request.Path;
        var ingreso = path.StartsWithSegments("/ingreso", StringComparison.OrdinalIgnoreCase);
        // FIN-044: la recuperación maneja el correo, la contraseña nueva y el token del enlace.
        var recuperacion = path.StartsWithSegments("/recuperar-contrasena", StringComparison.OrdinalIgnoreCase)
            || path.StartsWithSegments("/restablecer-contrasena", StringComparison.OrdinalIgnoreCase);
        var circuito = path.StartsWithSegments("/_blazor", StringComparison.OrdinalIgnoreCase);
        if (!context.Request.IsHttps && (ingreso || recuperacion || circuito))
        {
            context.Response.StatusCode = StatusCodes.Status400BadRequest;
            context.Response.ContentType = "text/plain; charset=utf-8";
            context.Response.Headers.CacheControl = "no-store";
            await context.Response.WriteAsync("Se requiere HTTPS para ingresar. Abrí la dirección HTTPS configurada para esta aplicación.");
            return;
        }

        if (recuperacion)
        {
            // El token no debe quedar en cachés ni salir en el encabezado Referer.
            context.Response.Headers.CacheControl = "no-store";
            context.Response.Headers["Referrer-Policy"] = "no-referrer";
        }

        await _next(context);
    }
}
