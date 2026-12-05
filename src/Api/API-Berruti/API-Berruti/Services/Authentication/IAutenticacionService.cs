using API_Berruti.DTOs.Authentication;

namespace API_Berruti.Services.Authentication;

public interface IAutenticacionService
{
    Task<RespuestaIngresoDto?> IngresarAsync(SolicitudIngresoDto solicitud);
    // null: el correo ya pertenece a una cuenta y no se creó otra.
    Task<RespuestaRegistroDto?> RegistrarAsync(SolicitudRegistroDto solicitud);
}
