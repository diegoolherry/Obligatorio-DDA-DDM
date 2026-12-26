using API_Berruti.Data;
using API_Berruti.DTOs.Authentication;
using API_Berruti.Models.Administration;
using Microsoft.EntityFrameworkCore;

namespace API_Berruti.Repositories.Administration;

public sealed class AgenciasRepository(BerrutiDbContext db) : IAgenciasRepository
{
    public async Task<IReadOnlyList<Agencia>> ListarAsync(CancellationToken cancellationToken) =>
        await db.Agencias.AsNoTracking().OrderBy(a => a.Nombre).ToListAsync(cancellationToken);

    public async Task<Agencia> CrearAsync(string nombre, string actorIdentificadorPublico, DateTime ahoraUtc, CancellationToken cancellationToken)
    {
        if (await db.Agencias.AnyAsync(a => a.Nombre == nombre, cancellationToken)) throw new AgenciaNombreRepetidoException();
        var agencia = new Agencia { Nombre = nombre };
        db.Agencias.Add(agencia);
        await GuardarAsync(agencia.Id, "crear", "Agencia creada", actorIdentificadorPublico, ahoraUtc, cancellationToken);
        return agencia;
    }

    public async Task<Agencia> RenombrarAsync(string agenciaId, string nombre, string actorIdentificadorPublico, DateTime ahoraUtc, CancellationToken cancellationToken)
    {
        var agencia = await db.Agencias.SingleOrDefaultAsync(a => a.Id == agenciaId, cancellationToken)
            ?? throw new KeyNotFoundException();
        if (agencia.Nombre == nombre) return agencia;
        if (await db.Agencias.AnyAsync(a => a.Id != agenciaId && a.Nombre == nombre, cancellationToken))
            throw new AgenciaNombreRepetidoException();
        agencia.Nombre = nombre;
        await GuardarAsync(agencia.Id, "actualizar", "Agencia renombrada", actorIdentificadorPublico, ahoraUtc, cancellationToken);
        return agencia;
    }

    // Transacción explícita: EF ordena la tabla agencia antes que auditoria_administrativa y el proveedor abre la suya recién
    // al llegar al INSERT de auditoría, así que sin esto un renombre quedaba confirmado aunque la auditoría fallara.
    private async Task GuardarAsync(string agenciaId, string accion, string detalle, string actorIdentificadorPublico,
        DateTime ahoraUtc, CancellationToken cancellationToken)
    {
        await using var transaccion = await db.Database.BeginTransactionAsync(cancellationToken);
        await db.GuardarConAuditoriaAsync(actorIdentificadorPublico, ahoraUtc, accion, "agencia", agenciaId, detalle);
        await transaccion.CommitAsync(cancellationToken);
    }

    public async Task<VinculoAgenciaRegistro> VincularAsync(string identificadorPublico, string agenciaId, string actorIdentificadorPublico, DateTime ahoraUtc, CancellationToken cancellationToken)
    {
        var actorId = await db.ResolverActorAsync(actorIdentificadorPublico);
        var objetivo = await db.Usuarios.AsNoTracking().SingleOrDefaultAsync(u => u.IdentificadorPublico == identificadorPublico, cancellationToken)
            ?? throw new KeyNotFoundException();
        if (!await db.Agencias.AnyAsync(a => a.Id == agenciaId, cancellationToken)) throw new KeyNotFoundException();

        try
        {
            await using var transaccion = await db.Database.BeginTransactionAsync(cancellationToken);
            // Mismo orden que la asignación de rol: primero la fila del usuario y después su membresía. Así un cambio de rol
            // simultáneo espera o se ve entero, y no puede quedar un vínculo en una cuenta que dejó de ser vendedora.
            await db.Database.ExecuteSqlInterpolatedAsync($"SELECT usuario_id FROM usuario WHERE usuario_id = {objetivo.Identificador} FOR UPDATE", cancellationToken);
            var membresia = (await db.UsuariosRoles.FromSqlInterpolated($"SELECT * FROM usuario_rol WHERE usuario_id = {objetivo.Identificador} FOR UPDATE")
                .AsNoTracking().ToListAsync(cancellationToken)).SingleOrDefault();
            if (membresia is null || !await db.Roles.AnyAsync(r => r.Identificador == membresia.RolId && r.Nombre == nameof(RolIngreso.Vendedor), cancellationToken))
                throw new CuentaNoVendedoraException();

            var vinculo = await db.VendedoresAgencia.SingleOrDefaultAsync(v => v.UsuarioId == objetivo.Identificador, cancellationToken);
            if (vinculo?.AgenciaId == agenciaId)
                return new(objetivo.IdentificadorPublico, objetivo.Correo, agenciaId, false);
            if (vinculo is null) db.VendedoresAgencia.Add(new VendedorAgencia { UsuarioId = objetivo.Identificador, AgenciaId = agenciaId });
            else vinculo.AgenciaId = agenciaId;
            db.AgregarAuditoria(actorId, ahoraUtc, "vincular_agencia", "usuario", objetivo.IdentificadorPublico, agenciaId);
            await db.SaveChangesAsync(cancellationToken);
            await transaccion.CommitAsync(cancellationToken);
            return new(objetivo.IdentificadorPublico, objetivo.Correo, agenciaId, true);
        }
        catch (Exception error) when (AsignacionRolConcurrenteException.EsConflictoEsperado(error))
        {
            db.ChangeTracker.Clear();
            throw new AsignacionRolConcurrenteException(error);
        }
    }
}
