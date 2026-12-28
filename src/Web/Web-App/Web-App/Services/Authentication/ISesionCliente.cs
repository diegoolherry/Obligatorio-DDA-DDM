using Web_App.Models.Authentication;
using Web_App.Models.Operational;

namespace Web_App.Services.Authentication;

public interface ISesionCliente
{
    EstadoSesion Estado { get; }
    Task<ResultadoAutenticacion> IngresarAsync(SolicitudIngresoDto solicitud);
    Task<ResultadoAutenticacion> SalirAsync();
    Task<ResultadoAutenticacion> ConsultarIdentidadAsync();
    Task<ResultadoAutenticacion> ProbarPasajeroAsync();
    Task<ResultadoAutenticacion> ProbarAdministradorAsync();
    Task<RespuestaApiAdministracion> SolicitarAdministradorAsync(HttpMethod metodo, string ruta, string? json = null);
    Task<RespuestaApiAdministracion> SolicitarAutenticadaAsync(HttpMethod metodo, string ruta, string? json = null);
    // Igual que la anterior, con un tiempo de espera propio (p. ej. el asistente de IA); por defecto usa el habitual.
    Task<RespuestaApiAdministracion> SolicitarAutenticadaAsync(HttpMethod metodo, string ruta, string? json, TimeSpan espera) =>
        SolicitarAutenticadaAsync(metodo, ruta, json);
    void Descartar();
    // FIN-045-03: identificador opaco de la cuenta con sesión, para no entregar a otra una venta sin confirmar.
    string? IdentificadorUsuario => null;
}
