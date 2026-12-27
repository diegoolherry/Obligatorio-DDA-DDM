using API_Berruti.DTOs.Operational;
using API_Berruti.Services.Operational;

namespace API_Berruti.Repositories.Operational;

// Contenido de una venta ya validado y normalizado. Huella identifica ese contenido frente a una clave repetida.
public sealed record VentaPedida(Guid ClaveVenta, string Huella, string? Nombre, string? Contacto, bool AceptaParados = false);

// Lo que se ofrece ahora para la selección pedida, con el precio del servidor.
public sealed record OfertaMostrador(ItinerarioDto Itinerario, IReadOnlyDictionary<int, int> AsientosPorOrden);

public interface IVentasMostradorRepository
{
    // Una sola transacción: bloquea la cuenta del vendedor, autoriza, resuelve la clave repetida y, si es una venta nueva,
    // cotiza y emite. Devuelve el identificador de la venta y si ya existía.
    Task<(string VentaId, bool Reutilizada)> VenderAsync(
        string identificadorPublico,
        VentaPedida pedida,
        Func<Task<VendedorAutorizado>> autorizar,
        Func<Task<OfertaMostrador>> cotizar,
        CancellationToken cancellationToken);

    // Nulo si no existe o si es de otra agencia; con agenciaId nulo (administración) se ve cualquiera.
    Task<VentaMostradorDetalleDto?> BuscarAsync(string ventaId, string? agenciaId, CancellationToken cancellationToken);
}
