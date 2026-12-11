using API_Berruti.DTOs.Catalogo;

namespace API_Berruti.Services.Catalogo;

// Regla de negocio que impide el cambio pedido (409); los datos inválidos son ArgumentException (400).
public class CatalogoConflictoException(string mensaje) : Exception(mensaje);

// MVP-007-10: las operaciones de feriados, excepciones y salidas reciben el actor autenticado y la fecha UTC del servidor para auditarse.
public interface ICatalogoAdministracionService
{
    Task<CatalogoAdministracionDto> ObtenerAsync();
    Task<BloqueAdministracionDto> CrearBloqueAsync(BloqueEscrituraDto dto);
    Task<BloqueAdministracionDto> ActualizarBloqueAsync(string id, BloqueEscrituraDto dto);
    Task EliminarBloqueAsync(string id);
    Task<RutaAdministracionDto> CrearRutaAsync(RutaEscrituraDto dto);
    Task<RutaAdministracionDto> ActualizarRutaAsync(string id, RutaEscrituraDto dto);
    Task EliminarRutaAsync(string id);
    Task<SalidaAdministracionDto> CrearSalidaAsync(SalidaEscrituraDto dto, string actorIdentificadorPublico, DateTime fechaUtc);
    Task<SalidaAdministracionDto> ActualizarSalidaAsync(string id, SalidaEscrituraDto dto, string actorIdentificadorPublico, DateTime fechaUtc);
    Task EliminarSalidaAsync(string id, string actorIdentificadorPublico, DateTime fechaUtc);
    Task<FeriadoDto> CrearFeriadoAsync(FeriadoEscrituraDto dto, string actorIdentificadorPublico, DateTime fechaUtc);
    Task<FeriadoDto> ActualizarFeriadoAsync(DateOnly fecha, FeriadoEscrituraDto dto, string actorIdentificadorPublico, DateTime fechaUtc);
    Task EliminarFeriadoAsync(DateOnly fecha, string actorIdentificadorPublico, DateTime fechaUtc);
    Task<ExcepcionAdministracionDto> CrearExcepcionAsync(ExcepcionEscrituraDto dto, string actorIdentificadorPublico, DateTime fechaUtc);
    Task<ExcepcionAdministracionDto> ActualizarExcepcionAsync(string id, ExcepcionEscrituraDto dto, string actorIdentificadorPublico, DateTime fechaUtc);
    Task EliminarExcepcionAsync(string id, string actorIdentificadorPublico, DateTime fechaUtc);
}
