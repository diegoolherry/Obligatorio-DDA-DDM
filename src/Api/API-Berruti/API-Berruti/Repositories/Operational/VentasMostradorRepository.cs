using System.Data;
using API_Berruti.Data;
using API_Berruti.DTOs.Administration;
using API_Berruti.DTOs.Operational;
using API_Berruti.Models.Operational;
using API_Berruti.Repositories.Administration;
using API_Berruti.Repositories.Authentication;
using API_Berruti.Services.Location;
using API_Berruti.Services.Operational;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace API_Berruti.Repositories.Operational;

// FIN-045-02: venta en efectivo sobre el mismo inventario que la Web. Orden de bloqueos: cuenta del vendedor, salidas
// (por id), servicios sin asientos numerados (por id, FIN-048) y contadores IC-, PG-, CO-, CS-, TI-. Es el orden de la
// compra web (salida, servicio y después contadores); ningún otro
// camino pide la cuenta de un vendedor teniendo alguno de los siguientes.
public sealed class VentasMostradorRepository(
    BerrutiDbContext contexto,
    ISeleccionCompra seleccion,
    IContadoresRepository contadores,
    ParametrosUbicacion parametros,
    TimeProvider reloj) : IVentasMostradorRepository
{
    public async Task<(string VentaId, bool Reutilizada)> VenderAsync(
        string identificadorPublico,
        VentaPedida pedida,
        Func<Task<VendedorAutorizado>> autorizar,
        Func<Task<OfertaMostrador>> cotizar,
        CancellationToken cancellationToken)
    {
        var usuarioId = await contexto.Usuarios.AsNoTracking().Where(u => u.IdentificadorPublico == identificadorPublico)
            .Select(u => u.Identificador).SingleOrDefaultAsync(cancellationToken);
        var nuevos = new List<object>();
        try
        {
            await using var transaccion = await contexto.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, cancellationToken);
            // La fila de la cuenta es la que bloquean el cambio de rol y el vínculo con la agencia: desde acá hasta el
            // commit no cambian, y las ventas del mismo vendedor (también las repetidas en paralelo) van de a una.
            if (usuarioId is not null) await BloquearCuentaAsync(usuarioId, transaccion, cancellationToken);
            var vendedor = await autorizar();

            var anterior = await contexto.Set<VentaMostrador>().AsNoTracking()
                .SingleOrDefaultAsync(v => v.VendedorId == vendedor.UsuarioId && v.ClaveVenta == pedida.ClaveVenta, cancellationToken);
            if (anterior is not null)
            {
                if (anterior.Huella != pedida.Huella) throw new ClaveVentaReutilizadaException();
                return (anterior.CompraId, true);
            }

            var oferta = await cotizar();
            var itinerario = oferta.Itinerario;
            SalidasBloqueadas bloqueadas;
            IReadOnlyDictionary<string, ServicioCompra> servicios;
            try
            {
                bloqueadas = await seleccion.BloquearSalidasAsync(itinerario, transaccion, cancellationToken);
                servicios = await seleccion.ValidarOfertaAsync(itinerario, bloqueadas, cancellationToken);
            }
            // La selección avisa que la oferta cambió (se editó o borró el servicio) con InvalidOperationException sin
            // causa. Las derivadas (AsientoNoDisponibleException) y las que envuelven otro error siguen su camino.
            catch (InvalidOperationException error) when (error.GetType() == typeof(InvalidOperationException) && error.InnerException is null)
            {
                throw new VentaConcurrenteException();
            }
            var ahoraUtc = AhoraUtc();
            var intentoId = await contadores.IncrementarAsync("IC-");
            // La venta se confirma en esta transacción: ocupa sus asientos con los tickets y no guarda holds.
            var (tramos, _) = await seleccion.AsignarAsientosAsync(intentoId, itinerario, servicios, oferta.AsientosPorOrden, ahoraUtc, pedida.AceptaParados, cancellationToken);

            var pago = new Pago
            {
                Id = await contadores.IncrementarAsync("PG-"),
                IntentoId = intentoId,
                ImporteEsperado = itinerario.PrecioTotal,
                ImportePagado = itinerario.PrecioTotal,
                Moneda = "UYU",
                Estado = EstadoPago.Aprobado,
                ClaveCreacion = Guid.NewGuid(),
                CreadoUtc = ahoraUtc,
                ActualizadoUtc = ahoraUtc
            };
            var precios = itinerario.Tramos.OrderBy(t => t.Orden)
                .Select(t => new TramoPago { PagoId = pago.Id, IntentoId = intentoId, Orden = t.Orden, Importe = t.Importe }).ToList();
            var compraId = await contadores.IncrementarAsync("CO-");
            var compraServicioIds = new List<string>(tramos.Count);
            var ticketIds = new List<string>(tramos.Count);
            for (var n = 0; n < tramos.Count; n++)
            {
                compraServicioIds.Add(await contadores.IncrementarAsync("CS-"));
                ticketIds.Add(await contadores.IncrementarAsync("TI-"));
            }

            // Los bloqueos pueden demorar: el corte por hora de salida se decide con la hora de este momento.
            var confirmadoUtc = AhoraUtc();
            ReglaSalida.Exigir([itinerario.Salida], confirmadoUtc, parametros);
            var plan = EmisionCompra.PrepararEfectivo(pago, precios,
                tramos.OrderBy(t => t.Orden).ToList(), compraId, compraServicioIds, ticketIds, confirmadoUtc);

            nuevos.Add(new IntentoCompra
            {
                Id = intentoId,
                Canal = CanalVenta.Mostrador,
                CreadoUtc = ahoraUtc,
                AceptaParados = pedida.AceptaParados,
                // Sin reserva: vence un microsegundo después (ck_intento_compra_plazo exige que sea posterior).
                HoldVenceUtc = ahoraUtc.AddTicks(10)
            });
            nuevos.AddRange(tramos);
            nuevos.Add(pago);
            nuevos.AddRange(precios);
            nuevos.Add(plan.Compra);
            nuevos.AddRange(plan.Servicios);
            nuevos.AddRange(plan.Tickets);
            nuevos.Add(new VentaMostrador
            {
                CompraId = compraId,
                VendedorId = vendedor.UsuarioId,
                AgenciaId = vendedor.AgenciaId,
                ClaveVenta = pedida.ClaveVenta,
                Huella = pedida.Huella,
                NombrePasajero = pedida.Nombre,
                ContactoPasajero = pedida.Contacto
            });
            contexto.AddRange(nuevos);
            await contexto.SaveChangesAsync(cancellationToken);
            // La inserción puede esperar las filas padre (agencia, servicio): última comprobación antes de confirmar.
            ReglaSalida.Exigir([itinerario.Salida], reloj, parametros);
            await transaccion.CommitAsync(cancellationToken);
            return (compraId, false);
        }
        catch (Exception error) when (AsignacionRolConcurrenteException.EsConflictoEsperado(error))
        {
            throw new VentaConcurrenteException();
        }
        finally
        {
            foreach (var entidad in nuevos) contexto.Entry(entidad).State = EntityState.Detached;
        }
    }

    public async Task<VentaMostradorDetalleDto?> BuscarAsync(string ventaId, string? agenciaId, CancellationToken cancellationToken)
    {
        var venta = await (from v in contexto.Set<VentaMostrador>().AsNoTracking()
                           join compra in contexto.Set<Compra>().AsNoTracking() on v.CompraId equals compra.Id
                           join pago in contexto.Set<Pago>().AsNoTracking() on compra.PagoId equals pago.Id
                           join agencia in contexto.Agencias.AsNoTracking() on v.AgenciaId equals agencia.Id
                           where v.CompraId == ventaId && (agenciaId == null || v.AgenciaId == agenciaId)
                           select new { Venta = v, Compra = compra, pago.Moneda, Agencia = agencia })
            .SingleOrDefaultAsync(cancellationToken);
        if (venta is null) return null;
        return new VentaMostradorDetalleDto
        {
            VentaId = venta.Compra.Id,
            ConfirmadoUtc = venta.Compra.ConfirmadoUtc,
            ImporteTotal = venta.Compra.ImporteTotal,
            Moneda = venta.Moneda,
            MedioPago = venta.Venta.MedioPago.ToString().ToLowerInvariant(),
            Agencia = new AgenciaDto(venta.Agencia.Id, venta.Agencia.Nombre),
            Tickets = await ConfirmacionesCompraRepository.TicketsEmitidos(contexto, venta.Compra.Id).ToListAsync(cancellationToken),
            NombrePasajero = venta.Venta.NombrePasajero,
            ContactoPasajero = venta.Venta.ContactoPasajero
        };
    }

    private async Task BloquearCuentaAsync(string usuarioId, IDbContextTransaction transaccion, CancellationToken cancellationToken)
    {
        await using var comando = contexto.Database.GetDbConnection().CreateCommand();
        comando.Transaction = transaccion.GetDbTransaction();
        comando.CommandText = "SELECT usuario_id FROM usuario WHERE usuario_id = @id FOR UPDATE";
        var parametro = comando.CreateParameter();
        parametro.ParameterName = "@id";
        parametro.Value = usuarioId;
        comando.Parameters.Add(parametro);
        await comando.ExecuteScalarAsync(cancellationToken);
    }

    private DateTime AhoraUtc()
    {
        var ticks = reloj.GetUtcNow().UtcDateTime.Ticks;
        return new DateTime(ticks - ticks % 10, DateTimeKind.Utc);
    }
}
