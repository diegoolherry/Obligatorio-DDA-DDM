using System.Globalization;
using Web_App.Models.Assistant;
using Web_App.Models.Operational;

namespace Web_App.Services.Assistant;

// FIN-022 (S8): parámetros de /itinerarios?origen=&destino=&fecha=&hora= generados por el asistente.
// Lógica pura: la página solo la consulta y decide qué mostrar.
public sealed record BusquedaPrecargada(string OrigenId, string DestinoId, DateOnly Fecha, TimeOnly? Hora)
{
    // Devuelve false (y null) ante cualquier dato ausente o inválido: la página se comporta como sin parámetros.
    public static bool TryCrear(string? origen, string? destino, string? fecha, string? hora, out BusquedaPrecargada? resultado)
    {
        resultado = null;
        if (string.IsNullOrWhiteSpace(origen) || string.IsNullOrWhiteSpace(destino) || origen == destino) return false;
        if (!DateOnly.TryParseExact(fecha, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var f)) return false;
        TimeOnly? h = null;
        if (!string.IsNullOrEmpty(hora))
        {
            if (!TimeOnly.TryParseExact(hora, "HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out var t)) return false;
            h = t;
        }
        resultado = new BusquedaPrecargada(origen, destino, f, h);
        return true;
    }

    public bool ParadasExisten(IEnumerable<ParadaDto> paradas)
    {
        var ids = paradas.Select(p => p.Id).ToHashSet();
        return ids.Contains(OrigenId) && ids.Contains(DestinoId);
    }

    // Solo una coincidencia exacta con la primera salida; sin hora o sin coincidencia no se elige nada.
    public ItinerarioDto? ElegirItinerario(IEnumerable<ItinerarioDto> itinerarios) =>
        Hora is { } h ? itinerarios.FirstOrDefault(i => TimeOnly.FromDateTime(i.Salida) == h) : null;

    public static string UrlCompra(SugerenciaViajeDto s) =>
        $"/itinerarios?origen={Uri.EscapeDataString(s.OrigenId)}&destino={Uri.EscapeDataString(s.DestinoId)}" +
        $"&fecha={s.Fecha.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)}&hora={s.Salida.ToString("HH:mm", CultureInfo.InvariantCulture).Replace(":", "%3A")}";
}
