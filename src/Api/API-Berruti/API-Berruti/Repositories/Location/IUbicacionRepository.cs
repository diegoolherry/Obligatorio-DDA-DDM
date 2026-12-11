using API_Berruti.DTOs.Location;
using API_Berruti.Models.Location;

namespace API_Berruti.Repositories.Location;

public interface IUbicacionRepository
{
    Task<string?> BuscarUsuarioIdPorPublicoAsync(string identificadorPublico);
    Task<ServicioUbicacionDto?> BuscarServicioAsync(string servicioId);
    // Servicios con salida en [desde, hasta) (hora local de Uruguay), ordenados por salida y Id; una página con el total del rango.
    Task<PaginaServiciosUbicacionDto> ListarServiciosAsync(DateTime desde, DateTime hasta, int pagina, int tamano);
    Task<PaginaServiciosUbicacionDto> ListarServiciosAsignadosAsync(string usuarioId, DateTime desde, DateTime hasta, int pagina, int tamano);
    // Primera salida a partir de `desde`; con usuarioId, solo entre los servicios asignados a ese cobrador.
    Task<DateTime?> BuscarProximaSalidaAsync(DateTime desde, string? usuarioId);
    Task<bool> EstaAsignadoAsync(string usuarioId, string servicioId);
    Task<PosicionRecibida?> BuscarUltimaPosicionAsync(string servicioId);
    // FIN-029: servicios con salida <= ahoraLocal <= llegada, ordenados por salida e Id, con su ruta y sin posición (la completa el servicio).
    Task<List<ViajeEnCursoDto>> ListarServiciosEnCursoAsync(DateTime ahoraLocal);
    // Posiciones de esos servicios recibidas desde desdeUtc (inclusive), en una sola consulta.
    Task<List<PosicionRecibida>> ListarPosicionesDesdeAsync(IReadOnlyCollection<string> servicioIds, DateTime desdeUtc);
    Task AgregarPosicionAsync(PosicionRecibida posicion);
    Task GuardarAsync();
}
