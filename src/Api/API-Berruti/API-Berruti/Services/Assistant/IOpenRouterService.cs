namespace API_Berruti.Services.Assistant;

// Mensaje enviado al modelo: Rol "system", "user" o "assistant".
public sealed record MensajeModelo(string Rol, string Contenido);

public interface IOpenRouterService
{
    // Devuelve el texto de choices[0].message.content. Lanza AsistenteNoDisponibleException ante cualquier falla del proveedor.
    Task<string> ResponderAsync(IReadOnlyList<MensajeModelo> mensajes, CancellationToken cancellationToken = default);
}
