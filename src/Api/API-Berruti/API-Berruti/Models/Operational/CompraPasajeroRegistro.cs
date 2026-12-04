namespace API_Berruti.Models.Operational;

// FIN-019: lecturas internas de las compras de un pasajero; no son contratos HTTP.
public sealed record CompraPasajeroRegistro(
    string CompraId,
    string IntentoId,
    decimal ImporteTotal,
    DateTime ConfirmadoUtc,
    string Moneda,
    EstadoPago EstadoPago);

// Un ticket emitido con el intento de la compra a la que pertenece.
public sealed record TicketCompraRegistro(string IntentoId, TicketRegistro Ticket);

public sealed record ComprasPasajeroLectura(
    IReadOnlyList<CompraPasajeroRegistro> Compras,
    IReadOnlyList<TicketCompraRegistro> Tickets);
