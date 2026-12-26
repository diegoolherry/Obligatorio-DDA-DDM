namespace API_Berruti.Services.Correos;

// FIN-043: URL pública de la Web para los enlaces de los correos simulados. Sin configurar usa la Web local.
public class ParametrosCorreos
{
    private const string UrlWebLocal = "https://localhost:7054/";

    public Uri MisCompras { get; init; } = new(UrlWebLocal + "pasajero/compras");

    // FIN-044: página de la Web que abre el enlace de recuperación.
    public Uri Restablecer { get; init; } = new(UrlWebLocal + "restablecer-contrasena");

    public Uri Restablecimiento(string token) => new(Restablecer.AbsoluteUri + "?token=" + Uri.EscapeDataString(token));

    public static ParametrosCorreos Desde(IConfiguration configuracion)
    {
        var valor = configuracion["Correos:UrlWeb"];
        if (string.IsNullOrWhiteSpace(valor)) return new ParametrosCorreos();
        if (!Uri.TryCreate(valor.Trim().TrimEnd('/') + "/", UriKind.Absolute, out var url) ||
            (url.Scheme != Uri.UriSchemeHttps && url.Scheme != Uri.UriSchemeHttp))
            throw new InvalidOperationException("Correos:UrlWeb debe ser una URL absoluta http o https.");
        return new ParametrosCorreos { MisCompras = new Uri(url, "pasajero/compras"), Restablecer = new Uri(url, "restablecer-contrasena") };
    }
}
