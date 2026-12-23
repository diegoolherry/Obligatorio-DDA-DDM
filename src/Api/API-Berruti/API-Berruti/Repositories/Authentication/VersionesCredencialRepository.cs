using API_Berruti.Data;
using Microsoft.EntityFrameworkCore;

namespace API_Berruti.Repositories.Authentication;

public sealed class VersionesCredencialRepository(BerrutiDbContext contexto) : IVersionesCredencialRepository
{
    public Task<int?> ConsultarAsync(string identificadorPublico, CancellationToken cancellationToken) =>
        contexto.Usuarios.AsNoTracking().Where(u => u.IdentificadorPublico == identificadorPublico)
            .Select(u => (int?)u.VersionCredencial).SingleOrDefaultAsync(cancellationToken);
}
