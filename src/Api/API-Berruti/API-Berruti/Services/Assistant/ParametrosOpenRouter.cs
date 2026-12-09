using System.Globalization;

namespace API_Berruti.Services.Assistant;

// Sección "OpenRouter". La clave es opcional al arrancar: solo falla al llamar al proveedor.
public record ParametrosOpenRouter
{
    public string? ApiKey { get; init; }
    // L10/L11 (Diego, 2026-12-07): modelo gratuito fijo y rápido; openrouter/free elige al azar modelos que razonan y
    // tardan más que la espera. Si el modelo responde 429, OpenRouter prueba las alternativas, también gratuitas.
    public const string ModeloPorDefecto = "nvidia/nemotron-3.5-lightning:free";
    public static readonly IReadOnlyList<string> AlternativosPorDefecto = ["google/gemma-4-26b-a4b-it:free", "openrouter/free"];
    public string Modelo { get; init; } = ModeloPorDefecto;
    public IReadOnlyList<string> Alternativos { get; init; } = AlternativosPorDefecto;
    public Uri BaseUrl { get; init; } = new("https://openrouter.ai/api/v1/");
    // Menor que los 45 s del chat en la Web (AsistenteCliente.Espera), para que el 502 llegue antes de que la Web desista.
    public const double TimeoutPorDefecto = 40;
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
            Modelo = ModeloElegido(modelo),
            Alternativos = AlternativosPorDefecto,
            BaseUrl = url,
            TimeoutSegundos = segundos
        };
    }

    // Solo modelos gratuitos: el proyecto no paga por el asistente (Diego, 2026-12-07).
    private static string ModeloElegido(string? configurado)
    {
        var modelo = string.IsNullOrWhiteSpace(configurado) ? ModeloPorDefecto : configurado.Trim();
        if (modelo != "openrouter/free" && !modelo.EndsWith(":free", StringComparison.Ordinal))
            throw new InvalidOperationException("OpenRouter:Modelo debe ser gratuito: openrouter/free o un modelo terminado en :free.");
        return modelo;
    }
}
