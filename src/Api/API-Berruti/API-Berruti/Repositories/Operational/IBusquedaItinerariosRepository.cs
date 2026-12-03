using API_Berruti.Models.Operational;

namespace API_Berruti.Repositories.Operational;

public interface IBusquedaItinerariosRepository
{
    Task<List<Parada>> ListarParadasAsync();
    Task<List<Tramo>> ListarTramosAsync();
    // Servicios con salida en [desde, hasta).
    Task<List<Servicio>> ListarServiciosAsync(DateTime desde, DateTime hasta);
    // Tarifas cuya vigencia incluye el día indicado.
    Task<List<Tarifa>> ListarTarifasVigentesAsync(DateTime dia);
    // Tarifas cuya vigencia toca [desde, hasta] (días, inclusive). La implementación por defecto consulta día por día;
    // el repositorio real la reemplaza por una sola consulta.
    async Task<List<Tarifa>> ListarTarifasDelPeriodoAsync(DateTime desde, DateTime hasta)
    {
        var tarifas = new Dictionary<string, Tarifa>(StringComparer.Ordinal);
        for (var dia = desde.Date; dia <= hasta.Date; dia = dia.AddDays(1))
            foreach (var tarifa in await ListarTarifasVigentesAsync(dia)) tarifas[tarifa.Id] = tarifa;
        return tarifas.Values.ToList();
    }
}
