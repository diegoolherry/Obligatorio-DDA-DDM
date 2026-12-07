using System.Globalization;

namespace API_Berruti.Services.Assistant;

// Sección "OpenRouter". La clave es opcional al arrancar: solo falla al llamar al proveedor.
public class ParametrosOpenRouter
{
    public string? ApiKey { get; init; }
    public string Modelo { get; init; } = "openrouter/free";
    public Uri BaseUrl { get; init; } = new("https://openrouter.ai/api/v1/");
    public double TimeoutSegundos { get; init; } = 12;

    public static ParametrosOpenRouter Desde(IConfiguration configuracion)
    {
        var seccion = configuracion.GetSection("OpenRouter");
        var modelo = seccion["Modelo"];
        var baseUrl = seccion["BaseUrl"];
        var timeout = seccion["TimeoutSegundos"];

        var url = new Uri("https://openrouter.ai/api/v1/");
        if (!string.IsNullOrWhiteSpace(baseUrl))
        {
            var texto = baseUrl.Trim();
            if (!texto.EndsWith('/')) texto += "/";
            if (!Uri.TryCreate(texto, UriKind.Absolute, out url) || (url.Scheme != Uri.UriSchemeHttps && url.Scheme != Uri.UriSchemeHttp))
                throw new InvalidOperationException("OpenRouter:BaseUrl debe ser una URL absoluta http(s).");
        }

        var segundos = 30d;
        if (!string.IsNullOrWhiteSpace(timeout)
            && (!double.TryParse(timeout, NumberStyles.Float, CultureInfo.InvariantCulture, out segundos) || segundos <= 0 || segundos > 300))
            throw new InvalidOperationException("OpenRouter:TimeoutSegundos debe ser un número entre 0 y 300.");

        return new ParametrosOpenRouter
        {
            ApiKey = string.IsNullOrWhiteSpace(seccion["ApiKey"]) ? null : seccion["ApiKey"]!.Trim(),
            Modelo = string.IsNullOrWhiteSpace(modelo) ? "openrouter/free" : modelo.Trim(),
            BaseUrl = url,
            TimeoutSegundos = segundos
        };
    }
}
