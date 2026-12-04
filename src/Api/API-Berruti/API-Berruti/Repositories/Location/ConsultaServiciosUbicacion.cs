using API_Berruti.DTOs.Location;

namespace API_Berruti.Repositories.Location;

public static class ConsultaServiciosUbicacion
{
    // Servicios con salida en [desde, hasta), ordenados por salida; el Id desempata para que las páginas sean estables.
    public static IQueryable<ServicioUbicacionDto> SalenEntre(this IQueryable<ServicioUbicacionDto> servicios, DateTime desde, DateTime hasta) =>
        servicios.Where(s => s.Salida >= desde && s.Salida < hasta).OrderBy(s => s.Salida).ThenBy(s => s.Id);
}
