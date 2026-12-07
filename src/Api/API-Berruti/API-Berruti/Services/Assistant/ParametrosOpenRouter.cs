using System.Globalization;

namespace API_Berruti.Services.Assistant;

// Sección "OpenRouter". La clave es opcional al arrancar: solo falla al llamar al proveedor.
public class ParametrosOpenRouter
{
    public string? ApiKey { get; init; }
    public string Modelo { get; init; } = "openrouter/free";
    public Uri BaseUrl { get; init; } = new("https://openrouter.ai/api/v1/");
    // Menor que los 15 s del cliente HTTP de la Web, para que el 502 llegue antes de que la Web desista.
    public const double TimeoutPorDefecto = 12;
    public double TimeoutSegundos { get; init; } = TimeoutPorDefecto;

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
            // La clave viaja como Bearer: http solo se admite en loopback (OpenRouter simulado en pruebas locales).
            if (!Uri.TryCreate(texto, UriKind.Absolute, out url) || !(url.Scheme == Uri.UriSchemeHttps || (url.Scheme == Uri.UriSchemeHttp && url.IsLoopback)))
                throw new InvalidOperationException("OpenRouter:BaseUrl debe ser una URL https (http solo en loopback).");
        }

        var segundos = TimeoutPorDefecto;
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
