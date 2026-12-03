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
    // Último día con servicios demo (hora de Uruguay): el reinicio local cubre hasta el fin de diciembre de 2026 (MVP-006 L22).
    public static readonly DateOnly UltimoDiaDemo = new(2026, 12, 31);

    // FIN-002 (mapa aprobado en FIN-017 S4): la salida demo Radial → Colonia usa el vehículo académico de 46 asientos.
    public const int AsientosVehiculoDemo = 46;

    public static EscenarioOperativo Construir(DateTime fecha) => ConstruirRango(fecha, DateOnly.FromDateTime(fecha));

    // Un día de servicios por cada fecha de [desde, hasta]; si hasta es anterior a desde, solo el día de desde.
    // Paradas, tramos y tarifas (vigentes un año desde el primer día) se crean una sola vez; cada día lleva su salida SA-n.
    public static EscenarioOperativo ConstruirRango(DateTime desde, DateOnly hasta)
    {
        var dia = desde.Date;
        var ombues = new Parada { Nombre = "Ombúes" };
        var radial = new Parada { Nombre = "Radial de Conchillas" };
        var colonia = new Parada { Nombre = "Colonia" };

        var ombuesRadial = new Tramo { OrigenId = ombues.Id, DestinoId = radial.Id };
        var radialColonia = new Tramo { OrigenId = radial.Id, DestinoId = colonia.Id };
        var dias = Enumerable.Range(0, Math.Max(0, hasta.DayNumber - DateOnly.FromDateTime(dia).DayNumber) + 1)
            .Select(n => CrearDia(dia.AddDays(n), n + 1, ombuesRadial, radialColonia, radial, colonia))
            .ToList();

        var tarifas = new[]
        {
            new Tarifa { TramoId = ombuesRadial.Id, Importe = 100.00m, VigenteDesde = dia, VigenteHasta = dia.AddYears(1) },
            new Tarifa { TramoId = radialColonia.Id, Importe = 250.00m, VigenteDesde = dia, VigenteHasta = dia.AddYears(1) },
        };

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
