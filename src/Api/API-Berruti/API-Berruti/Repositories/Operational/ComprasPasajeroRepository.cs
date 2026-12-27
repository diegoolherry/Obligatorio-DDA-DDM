using API_Berruti.Data;
using API_Berruti.Models.Operational;
using Microsoft.EntityFrameworkCore;

namespace API_Berruti.Repositories.Operational;

// FIN-019. El propietario sale de intento_compra.usuario_id, resuelto desde la identidad del token; nunca de un dato del cliente.
public sealed class ComprasPasajeroRepository : IComprasPasajeroRepository
{
    private readonly BerrutiDbContext _contexto;

    public ComprasPasajeroRepository(BerrutiDbContext contexto)
    {
        _contexto = contexto;
    }

    public async Task<ComprasPasajeroLectura> ListarDePasajeroAsync(string identificadorPublico, CancellationToken cancellationToken = default)
    {
        var pasajeroId = await TicketsRepository.BuscarUsuarioActivoConRolAsync(_contexto, identificadorPublico, "Pasajero", cancellationToken)
            ?? throw new UnauthorizedAccessException("La identidad no corresponde a un pasajero activo.");

        var compras = await ConsultaCompras(_contexto, pasajeroId).ToListAsync(cancellationToken);
        var tickets = await ConsultaTickets(_contexto, pasajeroId).ToListAsync(cancellationToken);
        return new ComprasPasajeroLectura(compras, tickets);
    }

    // Solo compras confirmadas (tabla compra) de intentos del pasajero, con el estado actual de su pago.
    public static IQueryable<CompraPasajeroRegistro> ConsultaCompras(BerrutiDbContext contexto, string pasajeroId) =>
        from intento in contexto.IntentosCompra.AsNoTracking()
        where intento.UsuarioId == pasajeroId
        join compra in contexto.Set<Compra>().AsNoTracking() on intento.Id equals compra.IntentoId
        join pago in contexto.Set<Pago>().AsNoTracking() on compra.PagoId equals pago.Id
        select new CompraPasajeroRegistro(compra.Id, compra.IntentoId, compra.ImporteTotal, compra.ConfirmadoUtc, pago.Moneda, pago.Estado);

    // Tickets emitidos de esas compras: ticket → compra_servicio → intento del pasajero, con el tramo congelado.
    public static IQueryable<TicketCompraRegistro> ConsultaTickets(BerrutiDbContext contexto, string pasajeroId) =>
        from intento in contexto.IntentosCompra.AsNoTracking()
        where intento.UsuarioId == pasajeroId
        join compraServicio in contexto.Set<CompraServicio>().AsNoTracking() on intento.Id equals compraServicio.IntentoId
        join ticket in contexto.Set<Ticket>().AsNoTracking() on compraServicio.Id equals ticket.CompraServicioId
        join tramo in contexto.TramosIntentoCompra.AsNoTracking()
            on new { compraServicio.IntentoId, compraServicio.Orden } equals new { tramo.IntentoId, tramo.Orden }
        join pago in contexto.Set<Pago>().AsNoTracking() on compraServicio.PagoId equals pago.Id
        select new TicketCompraRegistro(compraServicio.IntentoId, new TicketRegistro(ticket.Id, ticket.QrOpaco, ticket.UsadoUtc,
            tramo.Orden, tramo.ServicioId, tramo.TramoId, tramo.OrigenNombre, tramo.DestinoNombre, tramo.Salida, tramo.Llegada,
            tramo.PoliticaAsiento, tramo.NumeroAsiento, pago.Estado == EstadoPago.Devuelto, tramo.Parado));
}
