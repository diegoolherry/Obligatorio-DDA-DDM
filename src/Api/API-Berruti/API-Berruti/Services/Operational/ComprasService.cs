using API_Berruti.DTOs.Operational;
using API_Berruti.Repositories.Operational;
using API_Berruti.Services.Location;

namespace API_Berruti.Services.Operational;

public interface IComprasService
{
    Task<IReadOnlyList<CompraPasajeroDto>> ListarDelPasajeroAsync(string identificadorPublico, CancellationToken cancellationToken = default);
}

// FIN-019. El estado de cada ticket usa la misma regla que GET /api/tickets (TicketsService.Mapear).
public sealed class ComprasService : IComprasService
{
    private readonly IComprasPasajeroRepository _repositorio;
    private readonly TimeProvider _reloj;
    private readonly TimeZoneInfo _zona;

    public ComprasService(IComprasPasajeroRepository repositorio, TimeProvider reloj, ParametrosUbicacion parametros)
    {
        _repositorio = repositorio;
        _reloj = reloj;
        _zona = parametros.ZonaHoraria;
    }

    public async Task<IReadOnlyList<CompraPasajeroDto>> ListarDelPasajeroAsync(string identificadorPublico, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(identificadorPublico))
            throw new UnauthorizedAccessException("La identidad del pasajero es obligatoria.");
        var hoy = DateTime.SpecifyKind(TimeZoneInfo.ConvertTimeFromUtc(_reloj.GetUtcNow().UtcDateTime, _zona).Date, DateTimeKind.Unspecified);
        var lectura = await _repositorio.ListarDePasajeroAsync(identificadorPublico, cancellationToken);
        var ticketsPorIntento = lectura.Tickets.ToLookup(t => t.IntentoId, t => t.Ticket);

        return lectura.Compras
            .OrderByDescending(c => c.ConfirmadoUtc).ThenBy(c => c.CompraId, StringComparer.Ordinal)
            .Select(compra =>
            {
                var tickets = ticketsPorIntento[compra.IntentoId].OrderBy(t => t.Orden).ToList();
                return new CompraPasajeroDto
                {
                    CompraId = compra.CompraId,
                    ConfirmadoUtc = compra.ConfirmadoUtc,
                    ImporteTotal = compra.ImporteTotal,
                    Moneda = compra.Moneda,
                    EstadoPago = compra.EstadoPago,
                    OrigenNombre = tickets.FirstOrDefault()?.OrigenNombre ?? string.Empty,
                    DestinoNombre = tickets.LastOrDefault()?.DestinoNombre ?? string.Empty,
                    Salida = tickets.FirstOrDefault()?.Salida,
                    Tickets = tickets.Select(t => TicketsService.Mapear(t, hoy)).ToList()
                };
            })
            .ToList();
    }
}
