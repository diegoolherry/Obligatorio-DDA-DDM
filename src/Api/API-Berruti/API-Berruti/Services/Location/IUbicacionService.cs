using API_Berruti.DTOs.Location;

namespace API_Berruti.Services.Location;

public interface IUbicacionService
{
    // Servicios asignados al cobrador de hoy (día local de Uruguay) o, si no hay, del próximo día con servicios, paginados; lanza ArgumentException si la página o el tamaño son inválidos.
    Task<PaginaServiciosUbicacionDto> ListarServiciosAsignadosAsync(string identificadorPublico, int pagina, int tamano);
    Task<PublicacionPosicionResponse> PublicarAsync(string identificadorPublico, string servicioId, PublicarPosicionRequest solicitud);
    // Servicios de hoy (día local de Uruguay) o, si no hay, del próximo día con servicios, paginados; lanza ArgumentException si la página o el tamaño son inválidos.
    Task<PaginaServiciosUbicacionDto> ListarServiciosAsync(int pagina, int tamano);
    Task<ConsultaUbicacionResponse> ConsultarAsync(string servicioId);
    // FIN-029: servicios en curso (salida <= ahora <= llegada, hora de Uruguay) cuya última posición no está desactualizada.
    Task<List<ViajeEnCursoDto>> ListarViajesEnCursoAsync();
}
