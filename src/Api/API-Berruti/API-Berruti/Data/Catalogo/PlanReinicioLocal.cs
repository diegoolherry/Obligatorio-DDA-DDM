using API_Berruti.Models.Catalogo;
using API_Berruti.Models.Location;

namespace API_Berruti.Data.Catalogo;

// FIN-017 S8: plan puro del reinicio local (no toca la base). El reinicio genera todo el catálogo desde el día del reinicio hasta
// el último día con calendario cargado, y lo hace en lotes acotados: cada lote es una llamada y una transacción independientes.
public sealed record PlanReinicio(DateOnly Desde, DateOnly Hasta, IReadOnlyList<(DateOnly Desde, DateOnly Hasta)> Lotes)
{
    public int Dias => Lotes.Sum(l => l.Hasta.DayNumber - l.Desde.DayNumber + 1);
    // El día del reinicio es posterior al último día cargado: no hay nada que generar.
    public bool SinTrabajo => Lotes.Count == 0;
}

public static class PlanReinicioLocal
{
    // Tres días por lote. Medido con el catálogo enviado en memoria (ver tests/RouteCatalog): del 23/11 al 31/12/2026 son 39 días,
    // ≈ 2 000 salidas, ≈ 6 300 servicios y ≈ 70 000 asientos, o sea ≈ 1 800 asientos por día. Una sola transacción (o una semana,
    // ≈ 12 800 asientos) arriesga el DefaultCommandTimeout de 5 segundos de la conexión (FIN-017 L12) y mucha memoria de EF;
    // tres días dejan como máximo ≈ 6 600 asientos y ≈ 600 servicios por transacción (13 lotes) sin multiplicar las llamadas.
    public const int DiasPorLote = 3;

    // Asignaciones de cobrador por inserción masiva: el mismo orden de magnitud que los lotes de EF (un SaveChanges por mil filas).
    public const int AsignacionesPorLote = 1000;

    // Fecha local de Uruguay en el instante dado (la fecha UTC puede ir un día adelante por la noche).
    public static DateOnly Hoy(DateTimeOffset ahora, TimeZoneInfo zona) =>
        DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(ahora, zona).DateTime);

    // 31/12 del último año con calendario de feriados cargado: el mismo límite que usa GeneracionServiciosService.
    public static DateOnly UltimoDia(IEnumerable<Feriado> feriados)
    {
        var anios = feriados.Select(f => f.Fecha.Year).ToList();
        if (anios.Count == 0) throw new InvalidOperationException("No hay calendario de feriados cargado.");
        return new DateOnly(anios.Max(), 12, 31);
    }

    public static PlanReinicio Crear(DateOnly hoy, DateOnly ultimo, int diasPorLote = DiasPorLote)
    {
        if (diasPorLote < 1) throw new ArgumentOutOfRangeException(nameof(diasPorLote));
        var lotes = new List<(DateOnly, DateOnly)>();
        for (var desde = hoy; desde <= ultimo; desde = desde.AddDays(diasPorLote))
        {
            var hasta = desde.AddDays(diasPorLote - 1);
            lotes.Add((desde, hasta < ultimo ? hasta : ultimo));
        }
        return new PlanReinicio(hoy, ultimo, lotes);
    }

    public static List<IReadOnlyList<T>> Particionar<T>(IReadOnlyList<T> elementos, int tamano)
    {
        if (tamano < 1) throw new ArgumentOutOfRangeException(nameof(tamano));
        var lotes = new List<IReadOnlyList<T>>();
        for (var i = 0; i < elementos.Count; i += tamano)
            lotes.Add(elementos.Skip(i).Take(tamano).ToList());
        return lotes;
    }

    // S9: «el cobrador ve todos los servicios y elige en cuál compartir»: cada cobrador queda asignado a cada servicio.
    public static List<AsignacionCobrador> Asignaciones(IEnumerable<string> cobradores, IEnumerable<string> servicioIds)
    {
        var usuarios = cobradores.ToList();
        return servicioIds.SelectMany(servicioId => usuarios.Select(usuarioId => new AsignacionCobrador { UsuarioId = usuarioId, ServicioId = servicioId })).ToList();
    }
}
