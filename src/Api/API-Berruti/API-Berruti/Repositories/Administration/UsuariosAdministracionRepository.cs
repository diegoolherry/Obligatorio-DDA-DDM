using API_Berruti.Data;
using API_Berruti.DTOs.Authentication;
using API_Berruti.Models.Administration;
using API_Berruti.Models.Authentication;
using Microsoft.EntityFrameworkCore;

namespace API_Berruti.Repositories.Administration;

public sealed class UsuariosAdministracionRepository(BerrutiDbContext db) : IUsuariosAdministracionRepository
{
    public async Task<IReadOnlyList<(string IdentificadorPublico, string Correo, string? Rol, string? AgenciaId)>> ListarAsync(CancellationToken cancellationToken) =>
        await (from usuario in db.Usuarios.AsNoTracking()
               join membresia in db.UsuariosRoles.AsNoTracking() on usuario.Identificador equals membresia.UsuarioId into membresias
               from membresia in membresias.DefaultIfEmpty()
               join rol in db.Roles.AsNoTracking() on membresia.RolId equals rol.Identificador into roles
               from rol in roles.DefaultIfEmpty()
               join vinculo in db.VendedoresAgencia.AsNoTracking() on usuario.Identificador equals vinculo.UsuarioId into vinculos
               from vinculo in vinculos.DefaultIfEmpty()
               orderby usuario.Correo
               select new ValueTuple<string, string, string?, string?>(usuario.IdentificadorPublico, usuario.Correo,
                   rol == null ? null : rol.Nombre, vinculo == null ? null : vinculo.AgenciaId))
            .ToListAsync(cancellationToken);

    public async Task<AsignacionRolRegistro> AsignarRolAsync(string identificadorPublico, string rolNombre, string actorIdentificadorPublico, DateTime ahoraUtc, CancellationToken cancellationToken)
    {
        IdentificadorRecibido.Exigir(identificadorPublico);
        var objetivo = await db.Usuarios.SingleOrDefaultAsync(u => u.IdentificadorPublico == identificadorPublico, cancellationToken)
            ?? throw new KeyNotFoundException();
        var actorId = await db.Usuarios.AsNoTracking()
            .Where(u => u.IdentificadorPublico == actorIdentificadorPublico)
            .Select(u => u.Identificador)
            .SingleOrDefaultAsync(cancellationToken);
        if (actorId is null) throw new ActorAdministrativoInexistenteException();

        var rol = await db.Roles.SingleOrDefaultAsync(r => r.Nombre == rolNombre, cancellationToken)
            ?? throw new RolNoDisponibleException();

        try
        {
            await using var transaccion = await db.Database.BeginTransactionAsync(cancellationToken);
            // Bloqueo: la decisión depende de la membresía del objetivo y, para la regla del último administrador, de las demás
            // membresías Administrador. Se leen con SELECT ... FOR UPDATE dentro de la transacción (la lectura bloqueante ve lo
            // último confirmado, no la instantánea REPEATABLE READ; por eso la regla cuenta sobre esas filas bloqueadas y no con una
            // lectura común, que usaría la instantánea). Orden fijo para reducir interbloqueos entre cambios:
            // 1) fila del usuario objetivo (serializa cambios sobre el mismo usuario, tenga o no membresía; el gap lock de un
            //    FOR UPDATE sobre una fila inexistente no lo haría sin interbloqueo), 2) membresías Administrador (solo si se
            //    pide un rol distinto), 3) membresía del objetivo. Dos degradaciones simultáneas de los dos últimos
            //    administradores se serializan en el paso 2: la segunda espera, relee y recibe UltimoAdministradorException.
            // Si MySQL igual aborta (1205 espera vencida, 1213 interbloqueo) se traduce a AsignacionRolConcurrenteException (409).
            await db.Database.ExecuteSqlInterpolatedAsync($"SELECT usuario_id FROM usuario WHERE usuario_id = {objetivo.Identificador} FOR UPDATE", cancellationToken);
            var esAdministrador = rol.Nombre == nameof(RolIngreso.Administrador);
            string? rolAdministradorId = null;
            List<UsuarioRol> administradores = [];
            if (!esAdministrador)
            {
                rolAdministradorId = await db.Roles.AsNoTracking()
                    .Where(r => r.Nombre == nameof(RolIngreso.Administrador))
                    .Select(r => r.Identificador)
                    .SingleOrDefaultAsync(cancellationToken);
                if (rolAdministradorId is not null)
                    administradores = await db.UsuariosRoles.FromSqlInterpolated($"SELECT * FROM usuario_rol WHERE rol_id = {rolAdministradorId} ORDER BY usuario_id FOR UPDATE")
                        .AsNoTracking().ToListAsync(cancellationToken);
            }

            var membresia = (await db.UsuariosRoles.FromSqlInterpolated($"SELECT * FROM usuario_rol WHERE usuario_id = {objetivo.Identificador} FOR UPDATE")
                .ToListAsync(cancellationToken)).SingleOrDefault();
            // Se lee después del bloqueo del usuario, el mismo que toma AgenciasRepository para vincular.
            var vinculo = await db.VendedoresAgencia.SingleOrDefaultAsync(v => v.UsuarioId == objetivo.Identificador, cancellationToken);
            if (membresia?.RolId == rol.Identificador)
                return new(objetivo.IdentificadorPublico, objetivo.Correo, rol.Nombre, false, vinculo?.AgenciaId); // sin auditoría; el rollback libera los bloqueos

            // Regla: el sistema no puede quedar sin administradores. Con las filas bloqueadas, la cuenta es definitiva;
            // al lanzar, la transacción se descarta (rollback) sin tocar usuario_rol ni auditoría.
            if (membresia is not null && !esAdministrador && membresia.RolId == rolAdministradorId)
            {
                var otros = administradores.Count(m => m.UsuarioId != objetivo.Identificador);
                if (otros == 0) throw new UltimoAdministradorException();
            }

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
            // FIN-045-01: un cambio de rol nunca conserva el vínculo con una agencia; volver a ser vendedor exige vincular de nuevo.
            if (vinculo is not null)
            {
                db.VendedoresAgencia.Remove(vinculo);
                db.AgregarAuditoria(actorId, ahoraUtc, "desvincular_agencia", "usuario", objetivo.IdentificadorPublico, vinculo.AgenciaId);
            }
            await db.SaveChangesAsync(cancellationToken);
            // El cambio de rol cierra las sesiones de la cuenta (decisión de Diego, 2026-12-26): los JWT con la versión anterior
            // reciben 401. Se suma en la base, bajo el bloqueo de la fila, para no pisar el incremento de un restablecimiento.
            await db.Database.ExecuteSqlInterpolatedAsync($"UPDATE usuario SET version_credencial = version_credencial + 1 WHERE usuario_id = {objetivo.Identificador}", cancellationToken);
            await transaccion.CommitAsync(cancellationToken);
            return new(objetivo.IdentificadorPublico, objetivo.Correo, rol.Nombre, true);
        }
        catch (Exception error) when (AsignacionRolConcurrenteException.EsConflictoEsperado(error))
        {
            db.ChangeTracker.Clear();
            throw new AsignacionRolConcurrenteException(error);
        }
    }
}
