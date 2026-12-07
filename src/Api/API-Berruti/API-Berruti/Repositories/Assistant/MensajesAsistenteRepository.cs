using API_Berruti.Data;
using API_Berruti.Models.Assistant;
using Microsoft.EntityFrameworkCore;

namespace API_Berruti.Repositories.Assistant;

public class MensajesAsistenteRepository(BerrutiDbContext contexto) : IMensajesAsistenteRepository
{
    public static IQueryable<MensajeAsistente> ConsultaConversacion(BerrutiDbContext contexto, Guid conversacionId, string pasajeroId) =>
        contexto.MensajesAsistente.AsNoTracking().Where(m => m.ConversacionId == conversacionId && m.PasajeroId == pasajeroId).OrderBy(m => m.Id);

    public Task<string?> ObtenerPropietarioAsync(Guid conversacionId, CancellationToken cancellationToken = default) =>
        contexto.MensajesAsistente.AsNoTracking().Where(m => m.ConversacionId == conversacionId)
            .OrderBy(m => m.Id).Select(m => m.PasajeroId).FirstOrDefaultAsync(cancellationToken);

    public Task<List<MensajeAsistente>> ListarAsync(Guid conversacionId, string pasajeroId, CancellationToken cancellationToken = default) =>
        ConsultaConversacion(contexto, conversacionId, pasajeroId).ToListAsync(cancellationToken);

    public async Task AgregarParAsync(MensajeAsistente pregunta, MensajeAsistente respuesta, CancellationToken cancellationToken = default)
    {
        await contexto.MensajesAsistente.AddAsync(pregunta, cancellationToken);
        await contexto.MensajesAsistente.AddAsync(respuesta, cancellationToken);
        await contexto.SaveChangesAsync(cancellationToken);
    }
}
