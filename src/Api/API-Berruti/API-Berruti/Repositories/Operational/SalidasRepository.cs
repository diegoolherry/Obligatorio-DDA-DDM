using System.Data;
using API_Berruti.Data;
using API_Berruti.Models.Operational;
using API_Berruti.Repositories.Administration;
using API_Berruti.Services.Vehiculos;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace API_Berruti.Repositories.Operational;

public class SalidasRepository(BerrutiDbContext contexto) : ISalidasRepository
{
    public Task<List<Vehiculo>> ListarVehiculosAsync()
        => contexto.Vehiculos.AsNoTracking().OrderBy(v => v.CantidadAsientos).ThenBy(v => v.Id).ToListAsync();

    public Task<Vehiculo?> BuscarVehiculoAsync(string id) => contexto.Vehiculos.AsNoTracking().FirstOrDefaultAsync(v => v.Id == id);

    public Task<List<Salida>> ListarPorFechaAsync(DateOnly fecha)
        => contexto.Salidas.AsNoTracking().Where(s => s.Fecha == fecha).OrderBy(s => s.Id).ToListAsync();

    public async Task<Salida> ReasignarVehiculoAsync(string salidaId, Vehiculo nuevo, Func<IReadOnlyList<int>, IReadOnlyList<int>, CambioInventario> planificar)
    {
        await using var transaccion = await contexto.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        await BloquearSalidaAsync(salidaId, transaccion);

        var salida = await contexto.Salidas.SingleAsync(s => s.Id == salidaId);
        var asientos = await contexto.AsientosSalida.Where(a => a.SalidaId == salidaId).ToListAsync();
        // Usados = vendidos (sin filtro de tramo) ∪ toda retención de la salida, activa o vencida (S7).
        var vendidos = await OcupacionAsientosCompra.TicketsConfirmados(
                contexto.Set<Ticket>().AsNoTracking(),
                contexto.Set<CompraServicio>().AsNoTracking(),
                contexto.TramosIntentoCompra.AsNoTracking())
            .Where(t => t.SalidaId == salidaId && t.NumeroAsiento.HasValue)
            .Select(t => t.NumeroAsiento!.Value)
            .ToListAsync();
        var retenidos = await contexto.HoldsAsiento.AsNoTracking()
            .Where(h => h.SalidaId == salidaId)
            .Select(h => h.NumeroAsiento)
            .ToListAsync();

        var cambio = planificar(asientos.Select(a => a.NumeroAsiento).ToList(), vendidos.Union(retenidos).ToList());
        contexto.AsientosSalida.RemoveRange(asientos.Where(a => cambio.Quitar.Contains(a.NumeroAsiento)));
        contexto.AsientosSalida.AddRange(cambio.Agregar.Select(n => new AsientoSalida { SalidaId = salidaId, NumeroAsiento = n }));
        salida.VehiculoId = nuevo.Id;
        var servicios = await contexto.Servicios
            .Where(s => s.SalidaId == salidaId && s.PoliticaAsiento == PoliticaAsiento.AsignacionAutomatica)
            .ToListAsync();
        foreach (var servicio in servicios) servicio.Capacidad = nuevo.CantidadAsientos;

        await contexto.SaveChangesAsync();
        await transaccion.CommitAsync();
        return salida;
    }

    // La fila del modelo serializa los cambios simultáneos: cada auditoría registra el valor que realmente reemplazó.
    public async Task<Vehiculo> CambiarMaximoParadosAsync(string vehiculoId, int maximo, string actorIdentificadorPublico, DateTime fechaUtc)
    {
        await using var transaccion = await contexto.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        var vehiculo = (await contexto.Vehiculos.FromSqlInterpolated($"SELECT * FROM vehiculo WHERE vehiculo_id = {vehiculoId} FOR UPDATE").ToListAsync())
            .SingleOrDefault() ?? throw new KeyNotFoundException();
        if (vehiculo.MaximoParados == maximo) return vehiculo;
        var detalle = $"Máximo de parados: {vehiculo.MaximoParados} a {maximo}";
        vehiculo.MaximoParados = maximo;
        await contexto.GuardarConAuditoriaAsync(actorIdentificadorPublico, fechaUtc, "actualizar", "vehiculo", vehiculo.Id, detalle);
        await transaccion.CommitAsync();
        return vehiculo;
    }

    // Mismo bloqueo que toman la compra y la confirmación sobre la fila de la salida.
    private async Task BloquearSalidaAsync(string salidaId, IDbContextTransaction transaccion)
    {
        await using var comando = contexto.Database.GetDbConnection().CreateCommand();
        comando.Transaction = transaccion.GetDbTransaction();
        comando.CommandText = "SELECT fecha FROM salida WHERE salida_id = @salidaId FOR UPDATE";
        var parametro = comando.CreateParameter();
        parametro.ParameterName = "@salidaId";
        parametro.Value = salidaId;
        comando.Parameters.Add(parametro);
        var resultado = await comando.ExecuteScalarAsync();
        if (resultado is null || resultado == DBNull.Value) throw new KeyNotFoundException();
    }
}
