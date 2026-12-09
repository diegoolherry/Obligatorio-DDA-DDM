using API_Berruti.Data;
using API_Berruti.Models.Administration;
using API_Berruti.Repositories.Administration;
using API_Berruti.Models.Operational;
using API_Berruti.Services.Catalogo;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using MySql.Data.MySqlClient;

namespace API_Berruti.Repositories.Catalogo;

public class GeneracionServiciosRepository(BerrutiDbContext contexto) : IGeneracionServiciosRepository
{
    public Task<List<Tramo>> ListarTramosAsync() => contexto.Tramos.AsNoTracking().ToListAsync();

    public Task<List<Vehiculo>> ListarVehiculosAsync() => contexto.Vehiculos.AsNoTracking().ToListAsync();

    public Task<List<Tarifa>> ListarTarifasAsync() => contexto.Tarifas.AsNoTracking().ToListAsync();

    public Task<List<Salida>> ListarSalidasGeneradasAsync(DateOnly desde, DateOnly hasta) =>
        contexto.Salidas.AsNoTracking()
            .Where(s => s.SalidaCatalogoId != null && s.Fecha >= desde && s.Fecha <= hasta)
            .ToListAsync();

    public Task<List<Servicio>> ListarGeneradosAsync(DateTime desde, DateTime hasta) =>
        contexto.Servicios.AsNoTracking()
            .Where(s => s.SalidaCatalogoId != null && s.Salida >= desde && s.Salida < hasta)
            .ToListAsync();

    public async Task GuardarAsync(IReadOnlyList<Tramo> tramosNuevos, IReadOnlyList<Tarifa> tarifasNuevas, IReadOnlyList<PlanSalida> salidasNuevas, IReadOnlyList<Servicio> serviciosEnSalidasExistentes,
        string? actorIdentificadorPublico, DateTime fechaUtc)
    {
        await using var transaccion = await contexto.Database.BeginTransactionAsync();
        try
        {
            if (salidasNuevas.Count > 0)
            {
                // Un solo UPDATE reserva el rango del lote; la fila del contador queda bloqueada hasta confirmar.
                var ultimo = await BloquearContadorAsync();
                var ids = IdsSalida.Reservar(ultimo, salidasNuevas.Count);
                await contexto.Database.ExecuteSqlInterpolatedAsync(
                    $"UPDATE contador_entidad SET ultimo = {ultimo + salidasNuevas.Count} WHERE prefijo = {IdsSalida.Prefijo}");
                for (var i = 0; i < salidasNuevas.Count; i++) salidasNuevas[i].AsignarId(ids[i]);
            }

            // Sin actor (reinicio local, un seed) no hay auditoría; el controller nunca llega aquí sin actor.
            if (actorIdentificadorPublico is not null)
                await AgregarAuditoriaAsync(tramosNuevos, salidasNuevas.SelectMany(plan => plan.Servicios).Concat(serviciosEnSalidasExistentes), actorIdentificadorPublico, fechaUtc);

            contexto.Tramos.AddRange(tramosNuevos);
            contexto.Tarifas.AddRange(tarifasNuevas);
            foreach (var plan in salidasNuevas)
            {
                contexto.Salidas.Add(plan.Salida);
                contexto.ParadasSalida.AddRange(plan.Paradas);
                contexto.AsientosSalida.AddRange(plan.Asientos);
                contexto.Servicios.AddRange(plan.Servicios);
            }
            contexto.Servicios.AddRange(serviciosEnSalidasExistentes);
            // Un solo SaveChanges dentro de la transacción: el contador, los recursos y su auditoría se confirman o se descartan juntos.
            await contexto.SaveChangesAsync();
            await transaccion.CommitAsync();
        }
        // El UPDATE/SELECT ... FOR UPDATE del contador SA- que vence por 1205 (lock wait timeout) llega como DbException del
        // proveedor, no como DbUpdateException; junto con el interbloqueo (1213) y el choque de índice (1062) es un conflicto
        // de generación simultánea: 409 y reintento, con el rollback de todo. Cualquier otro error (p. ej. un timeout de
        // comando) no es un conflicto y se propaga como error del servidor.
        catch (Exception e) when (EsConflictoConcurrente(e))
        {
            contexto.ChangeTracker.Clear();
            throw new GeneracionConcurrenteException(e);
        }
        catch
        {
            contexto.ChangeTracker.Clear();
            throw;
        }
    }

    private async Task AgregarAuditoriaAsync(IEnumerable<Tramo> tramos, IEnumerable<Servicio> servicios, string actorIdentificadorPublico, DateTime fechaUtc)
    {
        var actorId = await contexto.Usuarios.AsNoTracking()
            .Where(usuario => usuario.IdentificadorPublico == actorIdentificadorPublico)
            .Select(usuario => usuario.Identificador).SingleOrDefaultAsync() ?? throw new ActorAdministrativoInexistenteException();
        var fechaAuditoriaUtc = DateTime.SpecifyKind(fechaUtc, DateTimeKind.Utc);
        foreach (var tramo in tramos) Agregar("tramo", tramo.Id, "Tramo generado");
        foreach (var servicio in servicios) Agregar("servicio", servicio.Id, "Servicio generado");

        void Agregar(string recurso, string objetivo, string detalle) =>
            contexto.AuditoriasAdministrativas.Add(new AuditoriaAdministrativa
            {
                ActorUsuarioId = actorId, FechaUtc = fechaAuditoriaUtc, Accion = "crear",
                Recurso = recurso, IdentificadorPublicoObjetivo = objetivo, DetalleSeguro = detalle
            });
    }

    private static bool EsConflictoConcurrente(Exception error)
    {
        for (var e = error; e is not null; e = e.InnerException)
            if (e is MySqlException { Number: 1205 or 1213 or 1062 }) return true;
        return false;
    }

    private async Task<int> BloquearContadorAsync()
    {
        await using var consulta = contexto.Database.GetDbConnection().CreateCommand();
        consulta.Transaction = contexto.Database.CurrentTransaction!.GetDbTransaction();
        consulta.CommandText = "SELECT ultimo FROM contador_entidad WHERE prefijo = 'SA-' FOR UPDATE";
        var valor = await consulta.ExecuteScalarAsync();
        if (valor is null || valor == DBNull.Value)
            throw new ContadorSalidasException("Falta el contador de salidas (SA-) preparado por el administrador.");
        return Convert.ToInt32(valor);
    }
}
