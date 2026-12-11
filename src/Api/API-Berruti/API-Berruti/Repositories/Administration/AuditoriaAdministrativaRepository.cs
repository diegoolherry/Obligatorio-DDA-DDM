using API_Berruti.Data;
using Microsoft.EntityFrameworkCore;

namespace API_Berruti.Repositories.Administration;

public sealed record AuditoriaAdministrativaRegistro(
    string ActorIdentificadorPublico,
    DateTime FechaUtc,
    string Accion,
    string Recurso,
    string IdentificadorPublicoObjetivo,
    string DetalleSeguro);

public interface IAuditoriaAdministrativaRepository
{
    Task<IReadOnlyList<AuditoriaAdministrativaRegistro>> ListarAsync(CancellationToken cancellationToken);
}

public sealed class AuditoriaAdministrativaRepository(BerrutiDbContext db) : IAuditoriaAdministrativaRepository
{
    public async Task<IReadOnlyList<AuditoriaAdministrativaRegistro>> ListarAsync(CancellationToken cancellationToken) =>
        await (from evento in db.AuditoriasAdministrativas.AsNoTracking()
               join actor in db.Usuarios.AsNoTracking() on evento.ActorUsuarioId equals actor.Identificador
               orderby evento.FechaUtc descending, evento.Id descending
               select new AuditoriaAdministrativaRegistro(
                   actor.IdentificadorPublico,
                   evento.FechaUtc,
                   evento.Accion,
                   evento.Recurso,
                   evento.IdentificadorPublicoObjetivo,
                   evento.DetalleSeguro))
            .ToListAsync(cancellationToken);
}
