using API_Berruti.Models.Assistant;

namespace API_Berruti.Repositories.Assistant;

public interface IMensajesAsistenteRepository
{
    // Identificador público del pasajero dueño de la conversación; nulo si no tiene mensajes.
    Task<string?> ObtenerPropietarioAsync(Guid conversacionId, CancellationToken cancellationToken = default);
    // Mensajes de la conversación ordenados por Id.
    Task<List<MensajeAsistente>> ListarAsync(Guid conversacionId, CancellationToken cancellationToken = default);
    // Pregunta y respuesta en un único SaveChangesAsync.
    Task AgregarParAsync(MensajeAsistente pregunta, MensajeAsistente respuesta, CancellationToken cancellationToken = default);
}
