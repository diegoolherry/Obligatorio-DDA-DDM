using API_Berruti.Data;
using Microsoft.EntityFrameworkCore;

namespace API_Berruti.Repositories.Administration;

public sealed class UsuariosAdministracionRepository(BerrutiDbContext db) : IUsuariosAdministracionRepository
{
    public async Task<IReadOnlyList<(string IdentificadorPublico, string Correo, string? Rol)>> ListarAsync(CancellationToken cancellationToken) =>
        await (from usuario in db.Usuarios.AsNoTracking()
               join membresia in db.UsuariosRoles.AsNoTracking() on usuario.Identificador equals membresia.UsuarioId into membresias
               from membresia in membresias.DefaultIfEmpty()
               join rol in db.Roles.AsNoTracking() on membresia.RolId equals rol.Identificador into roles
               from rol in roles.DefaultIfEmpty()
               orderby usuario.Correo
               select new ValueTuple<string, string, string?>(usuario.IdentificadorPublico, usuario.Correo, rol == null ? null : rol.Nombre))
            .ToListAsync(cancellationToken);
}
