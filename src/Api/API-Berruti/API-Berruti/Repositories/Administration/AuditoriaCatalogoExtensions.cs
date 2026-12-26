using API_Berruti.Data;
using API_Berruti.Models.Administration;
using Microsoft.EntityFrameworkCore;
using MySql.Data.MySqlClient;

namespace API_Berruti.Repositories.Administration;

// Guardado común de los repositorios del catálogo (paradas, tramos, servicios y tarifas): busca al actor, agrega la fila de
// auditoría y hace un único SaveChanges dentro de una transacción, así el cambio y su auditoría se confirman o se descartan juntos.
public static class AuditoriaCatalogoExtensions
{
    private const int ClaveDuplicada = 1062;

    /// <exception cref="ActorAdministrativoInexistenteException">El actor del token ya no existe: no se escribe nada (401).</exception>
    /// <exception cref="CatalogoEscrituraConcurrenteException">Concurrencia, bloqueo, interbloqueo o duplicado (409).</exception>
    public static async Task GuardarConAuditoriaAsync(this BerrutiDbContext contexto, string actorIdentificadorPublico,
        DateTime fechaUtc, string accion, string recurso, string objetivo, string detalle)
    {
        var actorId = await contexto.ResolverActorAsync(actorIdentificadorPublico);
        contexto.AgregarAuditoria(actorId, fechaUtc, accion, recurso, objetivo, detalle);
        try
        {
            // Si el llamador ya abrió una transacción, el guardado se suma a ella y la confirma él.
            if (contexto.Database.CurrentTransaction is not null)
            {
                await contexto.SaveChangesAsync();
                return;
            }
            // Transacción explícita: el proveedor solo abre la suya al llegar a un INSERT con identidad generada, así que un
            // UPDATE o DELETE anterior a la auditoría quedaba confirmado aunque esta fallara.
            await using var transaccion = await contexto.Database.BeginTransactionAsync();
            await contexto.SaveChangesAsync();
            await transaccion.CommitAsync();
        }
        catch (Exception e) when (EsConflictoEsperado(e)) { throw new CatalogoEscrituraConcurrenteException(e); }
    }

    /// <exception cref="ActorAdministrativoInexistenteException">El actor del token ya no existe (401).</exception>
    public static async Task<string> ResolverActorAsync(this BerrutiDbContext contexto, string actorIdentificadorPublico) =>
        await contexto.Usuarios.AsNoTracking()
            .Where(usuario => usuario.IdentificadorPublico == actorIdentificadorPublico)
            .Select(usuario => usuario.Identificador)
            .SingleOrDefaultAsync() ?? throw new ActorAdministrativoInexistenteException();

    public static void AgregarAuditoria(this BerrutiDbContext contexto, string actorId, DateTime fechaUtc,
        string accion, string recurso, string objetivo, string detalle) =>
        contexto.AuditoriasAdministrativas.Add(new AuditoriaAdministrativa
        {
            ActorUsuarioId = actorId, FechaUtc = DateTime.SpecifyKind(fechaUtc, DateTimeKind.Utc),
            Accion = accion, Recurso = recurso, IdentificadorPublicoObjetivo = objetivo, DetalleSeguro = detalle
        });

    private static bool EsConflictoEsperado(Exception error)
    {
        for (var actual = error; actual is not null; actual = actual.InnerException)
        {
            if (actual is DbUpdateConcurrencyException) return true;
            if (actual is MySqlException mysql
                && (AsignacionRolConcurrenteException.EsBloqueoOInterbloqueo(mysql.Number) || mysql.Number == ClaveDuplicada))
                return true;
        }
        return false;
    }
}
