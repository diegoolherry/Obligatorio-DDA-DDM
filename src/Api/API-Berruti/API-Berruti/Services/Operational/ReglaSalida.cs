using API_Berruti.Services.Location;

namespace API_Berruti.Services.Operational;

// Regla única de la compra web y del mostrador: un servicio salió cuando llegó su hora local de Uruguay (el instante
// exacto ya cuenta como salido), sea de hoy o de un día anterior. Las salidas se guardan en hora local.
internal static class ReglaSalida
{
    public static bool Salio(IEnumerable<DateTime> salidas, DateTime ahoraUtc, ParametrosUbicacion parametros)
    {
        var ahora = TimeZoneInfo.ConvertTimeFromUtc(ahoraUtc, parametros.ZonaHoraria);
        return salidas.Any(salida => salida <= ahora);
    }

    public static void Exigir(IEnumerable<DateTime> salidas, DateTime ahoraUtc, ParametrosUbicacion parametros)
    {
        if (Salio(salidas, ahoraUtc, parametros)) throw new ServicioYaSalioException();
    }

    public static void Exigir(IEnumerable<DateTime> salidas, TimeProvider reloj, ParametrosUbicacion parametros) =>
        Exigir(salidas, reloj.GetUtcNow().UtcDateTime, parametros);
}
