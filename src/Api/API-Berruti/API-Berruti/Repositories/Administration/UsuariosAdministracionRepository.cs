using API_Berruti.Data;
using API_Berruti.Models.Administration;
using API_Berruti.Models.Authentication;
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

    public async Task<AsignacionRolRegistro> AsignarRolAsync(string identificadorPublico, string rolNombre, string actorIdentificadorPublico, DateTime ahoraUtc, CancellationToken cancellationToken)
    {
        var objetivo = await db.Usuarios.SingleOrDefaultAsync(u => u.IdentificadorPublico == identificadorPublico, cancellationToken)
            ?? throw new KeyNotFoundException();
        var actorId = await db.Usuarios.AsNoTracking()
            .Where(u => u.IdentificadorPublico == actorIdentificadorPublico)
            .Select(u => u.Identificador)
            .SingleOrDefaultAsync(cancellationToken);
        if (actorId is null) throw new KeyNotFoundException();

        var rol = await db.Roles.SingleOrDefaultAsync(r => r.Nombre == rolNombre, cancellationToken)
            ?? throw new InvalidOperationException("El rol no está disponible.");
        var membresia = await db.UsuariosRoles.SingleOrDefaultAsync(m => m.UsuarioId == objetivo.Identificador, cancellationToken);
        if (membresia?.RolId == rol.Identificador)
            return new(objetivo.IdentificadorPublico, objetivo.Correo, rol.Nombre, false);

        try
        {
            await using var transaccion = await db.Database.BeginTransactionAsync(cancellationToken);
            if (membresia is not null)
            {
                db.UsuariosRoles.Remove(membresia);
                await db.SaveChangesAsync(cancellationToken);
            }

            db.UsuariosRoles.Add(new UsuarioRol { UsuarioId = objetivo.Identificador, RolId = rol.Identificador });
            db.AuditoriasAdministrativas.Add(new AuditoriaAdministrativa
            {
                ActorUsuarioId = actorId,
                FechaUtc = DateTime.SpecifyKind(ahoraUtc, DateTimeKind.Utc),
                Accion = "asignar_rol",
                Recurso = "usuario",
                IdentificadorPublicoObjetivo = objetivo.IdentificadorPublico,
                DetalleSeguro = rol.Nombre
            });
            await db.SaveChangesAsync(cancellationToken);
            await transaccion.CommitAsync(cancellationToken);
            return new(objetivo.IdentificadorPublico, objetivo.Correo, rol.Nombre, true);
        }
        catch (DbUpdateException error) when (AsignacionRolConcurrenteException.EsConflictoEsperado(error))
        {
            db.ChangeTracker.Clear();
            throw new AsignacionRolConcurrenteException(error);
        }
    }
}
