using API_Berruti.Models.Operational;
using API_Berruti.Services.Vehiculos;

namespace API_Berruti.Data;

// Escenario operativo ficticio que ReinicioLocal siembra en Development. Es puro: no toca la base.
public sealed record EscenarioOperativo(
    IReadOnlyList<Parada> Paradas,
    IReadOnlyList<Tramo> Tramos,
    IReadOnlyList<Servicio> Servicios,
    IReadOnlyList<Tarifa> Tarifas)
{
    public IReadOnlyList<Salida> Salidas { get; init; } = [];
    public IReadOnlyList<ParadaSalida> ParadasSalida { get; init; } = [];
    public IReadOnlyList<AsientoSalida> AsientosSalida { get; init; } = [];
}

public static class EscenarioOperativoDemo
{
    // FIN-021: coordenadas APROXIMADAS del centro de cada parada demo, las mismas de Ubicacion:Destinos en appsettings.json.
    // Menor confianza: Ombúes, Polancos y Agraciada. Son datos ficticios de demostración, no operativos.
    private static readonly IReadOnlyDictionary<string, (decimal Latitud, decimal Longitud)> CoordenadasDemo =
        new Dictionary<string, (decimal, decimal)>(StringComparer.Ordinal)
        {
            ["Radial de Conchillas"] = (-34.2370m, -58.0310m),
            ["Colonia"] = (-34.4626m, -57.8400m),
            ["Nueva Palmira"] = (-33.8760m, -58.4180m),
            ["Polancos"] = (-33.9350m, -58.3480m),
            ["Carmelo"] = (-33.9940m, -58.2780m),
            ["Conchillas"] = (-34.1630m, -58.0720m),
            ["Ombúes"] = (-34.0833m, -57.9667m),
            ["Agraciada"] = (-33.7433m, -58.3186m),
            ["Dolores"] = (-33.5436m, -58.2217m),
            ["Mercedes"] = (-33.2524m, -58.0305m),
        };

    // Crea una parada demo con sus coordenadas; una parada sin coordenadas conocidas queda sin ubicación.
    public static Parada CrearParada(string nombre)
    {
        var parada = new Parada { Nombre = nombre };
        if (CoordenadasDemo.TryGetValue(nombre, out var c)) (parada.Latitud, parada.Longitud) = (c.Latitud, c.Longitud);
        return parada;
    }

    // FIN-002 (mapa aprobado en FIN-017 S4): la salida demo Radial → Colonia usa el vehículo académico de 46 asientos.
    public const int AsientosVehiculoDemo = 46;

    public static EscenarioOperativo Construir(DateTime fecha) => ConstruirRango(fecha, DateOnly.FromDateTime(fecha));

    // Un día de servicios por cada fecha de [desde, hasta]; si hasta es anterior a desde, solo el día de desde.
    // Paradas, tramos y tarifas (vigentes un año desde el primer día) se crean una sola vez; cada día lleva su salida SA-n.
    public static EscenarioOperativo ConstruirRango(DateTime desde, DateOnly hasta) =>
        Armar(desde.Date, Math.Max(0, hasta.DayNumber - DateOnly.FromDateTime(desde).DayNumber) + 1, desde.Date.AddYears(1));

    // FIN-017 S8 («Conservarlo además del catálogo»): el mismo flujo Ombúes → Radial → Colonia todos los días de [desde, hasta],
    // una salida SA-1, SA-2, ... por día y las dos tarifas demo (100 y 250 UYU, no estimadas) vigentes de desde a hasta, para que
    // el catálogo las conserve y no estime esos dos tramos. Un rango vacío (desde > hasta) no crea servicios ni tarifas.
    public static EscenarioOperativo ConstruirRango(DateTime desde, DateTime hasta) =>
        Armar(desde.Date, Math.Max(0, DateOnly.FromDateTime(hasta).DayNumber - DateOnly.FromDateTime(desde).DayNumber + 1), hasta.Date);

    private static EscenarioOperativo Armar(DateTime desde, int cantidadDias, DateTime tarifasHasta)
    {
        var ombues = CrearParada("Ombúes");
        var radial = CrearParada("Radial de Conchillas");
        var colonia = CrearParada("Colonia");

        var ombuesRadial = new Tramo { OrigenId = ombues.Id, DestinoId = radial.Id };
        var radialColonia = new Tramo { OrigenId = radial.Id, DestinoId = colonia.Id };
        var dias = Enumerable.Range(0, cantidadDias)
            .Select(n => CrearDia(desde.AddDays(n), n + 1, ombuesRadial, radialColonia, radial, colonia))
            .ToList();

        var tarifas = cantidadDias == 0
            ? Array.Empty<Tarifa>()
            :
            [
                new Tarifa { TramoId = ombuesRadial.Id, Importe = 100.00m, VigenteDesde = desde, VigenteHasta = tarifasHasta },
                new Tarifa { TramoId = radialColonia.Id, Importe = 250.00m, VigenteDesde = desde, VigenteHasta = tarifasHasta },
            ];

        return new EscenarioOperativo([ombues, radial, colonia], [ombuesRadial, radialColonia],
            dias.SelectMany(d => d.Servicios).ToList(), tarifas)
        {
            Salidas = dias.Select(d => d.Salida).ToList(),
            ParadasSalida = dias.SelectMany(d => d.ParadasSalida).ToList(),
            AsientosSalida = dias.SelectMany(d => d.AsientosSalida).ToList()
        };
    }

    private sealed record DiaDemo(Servicio[] Servicios, Salida Salida, ParadaSalida[] ParadasSalida, AsientoSalida[] AsientosSalida);

    // Servicios, salida, paradas e inventario de asientos de un día; es la generación diaria que reutiliza todo el rango.
    private static DiaDemo CrearDia(DateTime dia, int numeroSalida, Tramo ombuesRadial, Tramo radialColonia, Parada radial, Parada colonia)
    {
        // FIN-002: el vehículo asignado a la salida determina su capacidad y su inventario de asientos.
        var vehiculo = Vehiculo.Academicos.Single(v => v.CantidadAsientos == AsientosVehiculoDemo);
        var salida = new Salida { Id = $"SA-{numeroSalida}", Fecha = DateOnly.FromDateTime(dia), VehiculoId = vehiculo.Id };
        var servicios = new[]
        {
            new Servicio
            {
                TramoId = ombuesRadial.Id, Salida = dia.AddHours(8), Llegada = dia.AddHours(8).AddMinutes(30),
                Capacidad = 30, PoliticaAsiento = PoliticaAsiento.SinAsiento
            },
            new Servicio
            {
                TramoId = radialColonia.Id, Salida = dia.AddHours(8).AddMinutes(45), Llegada = dia.AddHours(10),
                Capacidad = vehiculo.CantidadAsientos, PoliticaAsiento = PoliticaAsiento.AsignacionAutomatica, SalidaId = salida.Id,
                OrdenEmbarque = 1, OrdenDesembarque = 2
            },
        };
        return new DiaDemo(servicios, salida,
            [
                new ParadaSalida { SalidaId = salida.Id, Orden = 1, ParadaId = radial.Id },
                new ParadaSalida { SalidaId = salida.Id, Orden = 2, ParadaId = colonia.Id }
            ],
            InventarioSalida.CrearAsientos(salida, vehiculo).ToArray());
    }
}
