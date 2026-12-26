using API_Berruti.DTOs.Operational;

namespace API_Berruti.Services.Operational;

public interface IVentasMostradorService
{
    // Reutilizada indica que la clave ya correspondía a una venta del mismo vendedor con el mismo contenido.
    Task<(VentaMostradorDto Venta, bool Reutilizada)> VenderAsync(
        string identificadorPublico, SolicitudVentaMostradorDto solicitud, CancellationToken cancellationToken);

    // Para reimprimir: vendedores de la agencia de la venta y, sin restricción de agencia, la administración (D12).
    Task<VentaMostradorDetalleDto> ConsultarAsync(
        string identificadorPublico, bool esAdministrador, string ventaId, CancellationToken cancellationToken);
}
