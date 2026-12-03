using System.Linq.Expressions;
using API_Berruti.Data;
using API_Berruti.Models.Authentication;
using API_Berruti.Models.Operational;
using Microsoft.EntityFrameworkCore;

namespace API_Berruti.Repositories.Operational;

public sealed class AbonosRepository(BerrutiDbContext contexto) : IAbonosRepository
{
    public Task<PasajeroAbonos?> BuscarPasajeroPorCorreoAsync(string correo, CancellationToken cancellationToken = default) =>
        BuscarPasajeroAsync(cuenta => cuenta.Correo == correo, cancellationToken);

    public Task<PasajeroAbonos?> BuscarPasajeroPorIdentificadorPublicoAsync(string identificadorPublico, CancellationToken cancellationToken = default) =>
        BuscarPasajeroAsync(cuenta => cuenta.IdentificadorPublico == identificadorPublico, cancellationToken);

    private Task<PasajeroAbonos?> BuscarPasajeroAsync(Expression<Func<Usuario, bool>> filtro, CancellationToken cancellationToken) =>
        (from cuenta in contexto.Usuarios.AsNoTracking().Where(filtro)
         join membresia in contexto.UsuariosRoles.AsNoTracking() on cuenta.Identificador equals membresia.UsuarioId
         join rol in contexto.Roles.AsNoTracking() on membresia.RolId equals rol.Identificador
         where cuenta.Activo && rol.Nombre == "Pasajero"
         select new PasajeroAbonos(cuenta.Identificador, cuenta.Correo))
        .Cast<PasajeroAbonos?>().FirstOrDefaultAsync(cancellationToken);

    public async Task<Dictionary<string, string>> NombresDeParadasAsync(IEnumerable<string> paradaIds, CancellationToken cancellationToken = default)
    {
        var ids = paradaIds.Distinct(StringComparer.Ordinal).ToList();
        return await contexto.Paradas.AsNoTracking().Where(p => ids.Contains(p.Id))
            .ToDictionaryAsync(p => p.Id, p => p.Nombre, StringComparer.Ordinal, cancellationToken);
    }

    public Task<AsignacionAbonos?> BuscarVigenteAsync(string pasajeroId, string claveItinerario, DateTime primerDiaDelMes, CancellationToken cancellationToken = default) =>
        contexto.AsignacionesAbonos.AsNoTracking()
            .Where(a => a.PasajeroId == pasajeroId && a.ClaveItinerario == claveItinerario && a.VigenteDesde == primerDiaDelMes && a.Vigente == true)
            .FirstOrDefaultAsync(cancellationToken);

    public async Task<AsignacionAbonosRegistro?> BuscarAsignacionAsync(string asignacionId, CancellationToken cancellationToken = default)
    {
        var asignacion = await contexto.AsignacionesAbonos.AsNoTracking().SingleOrDefaultAsync(a => a.Id == asignacionId, cancellationToken);
        if (asignacion is null) return null;
        var correo = await contexto.Usuarios.AsNoTracking().Where(u => u.Identificador == asignacion.PasajeroId)
            .Select(u => u.Correo).SingleAsync(cancellationToken);
        var abonos = await contexto.Abonos.AsNoTracking().Where(a => a.AsignacionId == asignacionId).OrderBy(a => a.Orden).ToListAsync(cancellationToken);
        return new AsignacionAbonosRegistro(asignacion, correo, abonos);
    }

    public async Task<IReadOnlyList<AsignacionAbonosRegistro>> ListarVigentesDePasajeroAsync(PasajeroAbonos pasajero, CancellationToken cancellationToken = default)
    {
        var asignaciones = await contexto.AsignacionesAbonos.AsNoTracking()
            .Where(a => a.PasajeroId == pasajero.Id && a.Vigente == true).ToListAsync(cancellationToken);
        var ids = asignaciones.Select(a => a.Id).ToList();
        var abonos = await contexto.Abonos.AsNoTracking().Where(a => ids.Contains(a.AsignacionId)).OrderBy(a => a.Orden).ToListAsync(cancellationToken);
        return asignaciones
            .Select(a => new AsignacionAbonosRegistro(a, pasajero.Correo, abonos.Where(b => b.AsignacionId == a.Id).ToList()))
            .ToList();
    }

    // Un solo SaveChanges: el conjunto y sus abonos se guardan en una transacción o no se guarda nada.
    // La unicidad la garantiza el índice único (pasajero, itinerario, mes, vigente): si otra asignación ganó, falso.
    public async Task<bool> CrearAsync(AsignacionAbonos asignacion, IReadOnlyList<Abono> abonos, CancellationToken cancellationToken = default)
    {
        contexto.AsignacionesAbonos.Add(asignacion);
        contexto.Abonos.AddRange(abonos);
        try
        {
            await contexto.SaveChangesAsync(cancellationToken);
            return true;
        }
        catch (DbUpdateException)
        {
            contexto.ChangeTracker.Clear();
            if (await ExisteVigenteAsync(asignacion, null, cancellationToken)) return false;
            throw;
        }
    }

    public async Task<ResultadoReemplazo> ReemplazarAsync(string asignacionId, AsignacionAbonos nueva, IReadOnlyList<Abono> abonos, DateTime ahoraUtc, CancellationToken cancellationToken = default)
    {
        try
        {
            return await ReemplazarEnTransaccionAsync(asignacionId, nueva, abonos, ahoraUtc, cancellationToken);
        }
        // Espera de bloqueo vencida (1205) o interbloqueo (1213): la transacción ya se descartó al salir; el servicio lo
        // responde como conflicto. Cualquier otra excepción se relanza sin cambios.
        catch (Exception e) when (AbonosEscrituraConcurrenteException.EsBloqueoOInterbloqueo(e))
        {
            contexto.ChangeTracker.Clear();
            throw new AbonosEscrituraConcurrenteException(e);
        }
    }

    private async Task<ResultadoReemplazo> ReemplazarEnTransaccionAsync(string asignacionId, AsignacionAbonos nueva, IReadOnlyList<Abono> abonos, DateTime ahoraUtc, CancellationToken cancellationToken)
    {
        await using var transaccion = await contexto.Database.BeginTransactionAsync(cancellationToken);
        // Condicional: de dos renovaciones simultáneas solo una encuentra el conjunto todavía vigente, y un conjunto
        // suspendido entre la lectura y la escritura tampoco se reemplaza (L9). Vigente pasa a NULL antes del alta, así
        // una renovación dentro del mismo mes no choca con el índice único.
        var filas = await contexto.AsignacionesAbonos.Where(a => a.Id == asignacionId && a.Vigente == true && !a.Suspendida)
            .ExecuteUpdateAsync(s => s.SetProperty(a => a.ReemplazadaUtc, (DateTime?)ahoraUtc).SetProperty(a => a.Vigente, (bool?)null), cancellationToken);
        if (filas != 1)
        {
            await transaccion.RollbackAsync(cancellationToken);
            return ResultadoReemplazo.YaReemplazado;
        }
        contexto.AsignacionesAbonos.Add(nueva);
        contexto.Abonos.AddRange(abonos);
        try
        {
            await contexto.SaveChangesAsync(cancellationToken);
            await transaccion.CommitAsync(cancellationToken);
            return ResultadoReemplazo.Reemplazado;
        }
        // Un bloqueo envuelto en DbUpdateException no es un duplicado: sube para que ReemplazarAsync lo traduzca.
        catch (DbUpdateException e) when (!AbonosEscrituraConcurrenteException.EsBloqueoOInterbloqueo(e))
        {
            contexto.ChangeTracker.Clear();
            await transaccion.RollbackAsync(cancellationToken);
            // Tras el rollback el conjunto reemplazado vuelve a estar vigente: se excluye de la comprobación.
            if (await ExisteVigenteAsync(nueva, asignacionId, cancellationToken)) return ResultadoReemplazo.ItinerarioDuplicado;
            throw;
        }
    }

    // Falso si el conjunto ya no es vigente (otra renovación lo reemplazó): ninguna fila afectada.
    // Un bloqueo o interbloqueo de MySQL (1205/1213) se informa como AbonosEscrituraConcurrenteException.
    public async Task<bool> EstablecerSuspensionAsync(string asignacionId, bool suspendida, CancellationToken cancellationToken = default)
    {
        try
        {
            return await contexto.AsignacionesAbonos.Where(a => a.Id == asignacionId && a.Vigente == true)
                .ExecuteUpdateAsync(s => s.SetProperty(a => a.Suspendida, suspendida), cancellationToken) == 1;
        }
        catch (Exception e) when (AbonosEscrituraConcurrenteException.EsBloqueoOInterbloqueo(e))
        {
            throw new AbonosEscrituraConcurrenteException(e);
        }
    }

    private Task<bool> ExisteVigenteAsync(AsignacionAbonos a, string? exceptoId, CancellationToken cancellationToken) =>
        contexto.AsignacionesAbonos.AsNoTracking().AnyAsync(x => x.Id != exceptoId && x.Vigente == true && x.PasajeroId == a.PasajeroId
            && x.ClaveItinerario == a.ClaveItinerario && x.VigenteDesde == a.VigenteDesde, cancellationToken);
}
