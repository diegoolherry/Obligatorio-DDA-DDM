using API_Berruti.DTOs.Location;
using API_Berruti.Models.Location;

namespace API_Berruti.Repositories.Location;

public interface IUbicacionRepository
{
    Task<string?> BuscarUsuarioIdPorPublicoAsync(string identificadorPublico);
    Task<ServicioUbicacionDto?> BuscarServicioAsync(string servicioId);
    // Servicios con salida en [desde, hasta) (hora local de Uruguay), ordenados por salida.
    Task<IReadOnlyList<ServicioUbicacionDto>> ListarServiciosAsync(DateTime desde, DateTime hasta);
    Task<IReadOnlyList<ServicioUbicacionDto>> ListarServiciosAsignadosAsync(string usuarioId, DateTime desde, DateTime hasta);
    // Primera salida a partir de `desde`; con usuarioId, solo entre los servicios asignados a ese cobrador.
    Task<DateTime?> BuscarProximaSalidaAsync(DateTime desde, string? usuarioId);
    Task<bool> EstaAsignadoAsync(string usuarioId, string servicioId);
    Task<PosicionRecibida?> BuscarUltimaPosicionAsync(string servicioId);
    Task AgregarPosicionAsync(PosicionRecibida posicion);
    Task GuardarAsync();
}
