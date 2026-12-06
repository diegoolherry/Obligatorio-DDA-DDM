using API_Berruti.Data;
using API_Berruti.Data.Catalogo;

// FIN-021: el seed de demostración asigna coordenadas válidas a todas sus paradas.
internal static class SeedStopCoordinatesChecks
{
    public static void Run(string json, Action<bool, string> check)
    {
        var escenario = EscenarioOperativoDemo.ConstruirRango(new DateTime(2026, 7, 1), new DateTime(2026, 7, 3));
        var sembrado = HorariosPublicados.Construir(HorariosPublicados.Leer(json), escenario.Paradas);
        var paradas = escenario.Paradas.Concat(sembrado.ParadasNuevas).ToList();
        check(paradas.Count == 10, $"FIN-021 the demo seed creates the 10 stops (got {paradas.Count})");
        var sinCoordenadas = paradas.Where(p => p.Latitud is null || p.Longitud is null).Select(p => p.Nombre).ToList();
        check(sinCoordenadas.Count == 0, $"FIN-021 every demo stop has coordinates (missing: {string.Join(", ", sinCoordenadas)})");
        check(paradas.All(p => p.Latitud is >= -90 and <= 90 && p.Longitud is >= -180 and <= 180),
            "FIN-021 demo stop coordinates are within latitude -90..90 and longitude -180..180");
        var colonia = paradas.Single(p => p.Nombre == "Colonia");
        check(colonia is { Latitud: -34.4626m, Longitud: -57.8400m }, "FIN-021 Colonia keeps the approximate coordinates already used for arrival estimates");
    }
}
