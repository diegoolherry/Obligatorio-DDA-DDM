using System.Globalization;
using API_Berruti.DTOs.Catalogo;
using API_Berruti.Models.Catalogo;

namespace API_Berruti.Data.Catalogo;

// Projects the recognized 2026 calendar rules onto the 2027 demo year. This is not a published 2027 schedule.
public sealed record PlanCalendarioDemostracion2027(
    DateOnly Desde, DateOnly Hasta, IReadOnlyList<BloqueHorario> BloquesAExtender,
    IReadOnlyList<Feriado> FeriadosAAgregar, IReadOnlyList<ExcepcionCalendario> ExcepcionesAAgregar);

public sealed record ResultadoDemostracion2027(int Lotes, int ServiciosCreados, int ServiciosExistentes, int SalidasCreadas, int SalidasExistentes);

public static class PlanDemostracion2027
{
    private static readonly DateOnly Desde2027 = new(2027, 1, 1);
    private static readonly DateOnly Hasta2027 = new(2027, 12, 31);
    private static readonly DateOnly Turismo2026Desde = new(2026, 3, 30);
    private static readonly DateOnly Turismo2026Hasta = new(2026, 4, 5);
    private static readonly DateOnly Turismo2027Desde = new(2027, 3, 22);
    private static readonly DateOnly Turismo2027Hasta = new(2027, 3, 28);

    public const string Argumento = "--sembrar-demo-2027";
    public const string ArgumentoProduccion = "--sembrar-demo-2027-confirmado";
    public const string PrefijoHasta = "--hasta=";

    // Pure argument validation: the seed argument first (base outside Production, confirmed in Production), then an
    // optional --hasta=yyyy-MM in 2027. Returns the generation range; the calendar plan always covers the full year.
    public static bool TryLeerArgumentos(string[] args, bool esProduccion, out (DateOnly Desde, DateOnly Hasta) rango)
    {
        rango = default;
        if (args is null || args.Length is < 1 or > 2 ||
            !string.Equals(args[0], esProduccion ? ArgumentoProduccion : Argumento, StringComparison.Ordinal)) return false;
        if (args.Length == 1) { rango = (Desde2027, Hasta2027); return true; }
        if (!args[1].StartsWith(PrefijoHasta, StringComparison.Ordinal)) return false;
        var mes = args[1][PrefijoHasta.Length..];
        if (mes.Length != 7 || !DateTime.TryParseExact(mes, "yyyy-MM", CultureInfo.InvariantCulture, DateTimeStyles.None, out var fecha) ||
            fecha.Year != 2027) return false;
        rango = (Desde2027, new DateOnly(2027, fecha.Month, DateTime.DaysInMonth(2027, fecha.Month)));
        return true;
    }

    public static PlanCalendarioDemostracion2027 Crear(ArchivoHorarios archivo, IEnumerable<BloqueHorario> bloques,
        IEnumerable<Feriado> feriados, IEnumerable<ExcepcionCalendario> excepciones)
    {
        var fuentes = archivo.Bloques ?? throw new InvalidOperationException("La transcripción no tiene bloques.");
        var existentes = bloques.ToList();
        var objetivos = fuentes.Where(b => b.VigenteHasta == "2026-12-31").ToList();
        if (objetivos.Count == 0 || fuentes.Select(b => b.Clave).Distinct(StringComparer.Ordinal).Count() != fuentes.Count)
            throw new InvalidOperationException("No se reconocieron bloques de fuente con vigencia hasta 2026-12-31.");
        if (!existentes.Where(b => b.Activo).Select(b => b.Clave).Order(StringComparer.Ordinal)
            .SequenceEqual(fuentes.Select(b => b.Clave).Order(StringComparer.Ordinal)))
            throw new InvalidOperationException("Los bloques activos no coinciden exactamente con las claves de la fuente.");

        var extender = new List<BloqueHorario>();
        foreach (var fuente in fuentes)
        {
            var fuenteCoincidente = fuentes.Count(b => b.Clave == fuente.Clave);
            var guardados = existentes.Where(b => b.Clave == fuente.Clave).ToList();
            if (fuenteCoincidente != 1 || guardados.Count != 1)
                throw new InvalidOperationException($"El bloque {fuente.Clave} no coincide de forma única con la fuente.");
            var guardado = guardados[0];
            var desde = Fecha(fuente.VigenteDesde);
            var hasta = Fecha(fuente.VigenteHasta);
            var finEsperado = fuente.VigenteHasta == "2026-12-31" ? Hasta2027.ToDateTime(TimeOnly.MinValue).Date : Fecha(fuente.VigenteHasta)?.ToDateTime(TimeOnly.MinValue).Date;
            if (!guardado.Activo || guardado.Nombre != fuente.Nombre || guardado.Empresa != (fuente.Empresa ?? string.Empty) ||
                guardado.FuenteUrl != (archivo.Fuente?.Url ?? string.Empty) || guardado.VigenteDesde?.Date != desde?.ToDateTime(TimeOnly.MinValue).Date ||
                guardado.VigenteHasta?.Date != hasta?.ToDateTime(TimeOnly.MinValue).Date && guardado.VigenteHasta?.Date != finEsperado)
                throw new InvalidOperationException($"El bloque {fuente.Clave} está inactivo o tiene metadatos/vigencia incompatibles.");
            if (objetivos.Contains(fuente))
            {
                if (guardado.VigenteHasta?.Date != Hasta2027.ToDateTime(TimeOnly.MinValue).Date) extender.Add(guardado);
            }
        }

        var feriados2027 = (archivo.Feriados ?? []).Select(f => new Feriado
        {
            Fecha = Fecha(f.Fecha)!.Value.ToDateTime(TimeOnly.MinValue).AddYears(1), Nombre = f.Nombre
        }).ToList();
        var feriados2026Esperados = new[] { new DateOnly(2026, 1, 1), new DateOnly(2026, 5, 1), new DateOnly(2026, 7, 18), new DateOnly(2026, 8, 25), new DateOnly(2026, 12, 25) };
        if (feriados2027.Count != 5 || !feriados2027.Select(f => DateOnly.FromDateTime(f.Fecha)).Order().SequenceEqual(feriados2026Esperados.Select(f => f.AddYears(1)).Order()))
            throw new InvalidOperationException("La fuente no coincide con los cinco feriados fijos reconocidos de 2026.");
        var feriadosExistentes = feriados.Where(f => f.Fecha.Year == 2027).ToList();
        if (feriadosExistentes.Any(f => feriados2027.All(d => d.Fecha.Date != f.Fecha.Date || d.Nombre != f.Nombre)))
            throw new InvalidOperationException("Hay feriados 2027 distintos de la proyección reconocida.");
        var feriadosFaltantes = feriados2027.Where(d => feriadosExistentes.All(f => f.Fecha.Date != d.Fecha.Date)).ToList();

        var excepcionesFuente = archivo.Excepciones ?? [];
        var cierres = excepcionesFuente.Where(e => e.Tipo == nameof(TipoExcepcion.SinServicio)).ToList();
        var turismo = excepcionesFuente.Where(e => e.Tipo == nameof(TipoExcepcion.ConsultarAgencia) && Fecha(e.Desde) == Turismo2026Desde && Fecha(e.Hasta) == Turismo2026Hasta).ToList();
        var cierresEsperados = new[] { new DateOnly(2026, 1, 1), new DateOnly(2026, 5, 1), new DateOnly(2026, 12, 25) };
        if (cierres.Count != 3 || !cierres.Select(e => Fecha(e.Desde)).Order().SequenceEqual(cierresEsperados.Select(f => (DateOnly?)f).Order()) ||
            cierres.Any(e => Fecha(e.Desde) != Fecha(e.Hasta)) || turismo.Count != 1 || excepcionesFuente.Count != 4 || excepcionesFuente.Any(e => e.Bloque is not null))
            throw new InvalidOperationException("Las reglas de calendario 2026 no coinciden con la proyección demo reconocida.");
        var excepciones2027 = cierres.Select((e, i) => NuevaExcepcion(i, Fecha(e.Desde)!.Value.AddYears(1), Fecha(e.Hasta)!.Value.AddYears(1), TipoExcepcion.SinServicio, e.Motivo))
            .Append(NuevaExcepcion(3, Turismo2027Desde, Turismo2027Hasta, TipoExcepcion.ConsultarAgencia, turismo[0].Motivo)).ToList();
        if (excepciones2027.Any(e => e.Desde < Desde2027.ToDateTime(TimeOnly.MinValue) || e.Hasta > Hasta2027.ToDateTime(TimeOnly.MinValue)))
            throw new InvalidOperationException("La proyección contiene una excepción fuera de 2027.");

        var excepcionesExistentes = excepciones.ToList();
        var coincidentes = new HashSet<string>(StringComparer.Ordinal);
        foreach (var existente in excepcionesExistentes.Where(e => e.Desde.Date <= Hasta2027.ToDateTime(TimeOnly.MinValue).Date && e.Hasta.Date >= Desde2027.ToDateTime(TimeOnly.MinValue).Date))
        {
            var coincidencia = excepciones2027.SingleOrDefault(e => e.Desde.Date == existente.Desde.Date && e.Hasta.Date == existente.Hasta.Date && e.Tipo == existente.Tipo && e.Motivo == existente.Motivo && existente.BloqueId is null);
            if (coincidencia is null || !coincidentes.Add(coincidencia.Id))
                throw new InvalidOperationException("Hay excepciones de calendario 2027 inesperadas, duplicadas o superpuestas.");
        }
        var excepcionesFaltantes = excepciones2027.Where(e => !coincidentes.Contains(e.Id)).ToList();
        return new PlanCalendarioDemostracion2027(Desde2027, Hasta2027, extender, feriadosFaltantes, excepcionesFaltantes);
    }

    // A full year in one generation call is one transaction with hundreds of thousands of seat rows, which exceeds the
    // connection command timeout. Reuse the local reset batch size: each batch is an independent, repeatable generation call.
    public static async Task<ResultadoDemostracion2027> GenerarPorLotesAsync(PlanCalendarioDemostracion2027 plan,
        Func<GenerarServiciosDto, Task<ResultadoGeneracionDto>> generarLote, Action<DateOnly, DateOnly, ResultadoGeneracionDto>? alTerminarLote = null,
        DateOnly? hastaGeneracion = null)
    {
        ArgumentNullException.ThrowIfNull(generarLote);
        var fin = hastaGeneracion ?? plan.Hasta;
        if (fin < plan.Desde || fin > plan.Hasta)
            throw new ArgumentOutOfRangeException(nameof(hastaGeneracion), "El fin de generación debe estar dentro del plan.");
        int lotes = 0, serviciosCreados = 0, serviciosExistentes = 0, salidasCreadas = 0, salidasExistentes = 0;
        foreach (var (desde, hasta) in PlanReinicioLocal.Crear(plan.Desde, fin).Lotes)
        {
            var resultado = await generarLote(new GenerarServiciosDto { Desde = desde, Hasta = hasta });
            lotes++;
            serviciosCreados += resultado.ServiciosCreados;
            serviciosExistentes += resultado.ServiciosExistentes;
            salidasCreadas += resultado.SalidasCreadas;
            salidasExistentes += resultado.SalidasExistentes;
            alTerminarLote?.Invoke(desde, hasta, resultado);
        }
        return new ResultadoDemostracion2027(lotes, serviciosCreados, serviciosExistentes, salidasCreadas, salidasExistentes);
    }

    private static DateOnly? Fecha(string? valor) => valor is null ? null : DateOnly.ParseExact(valor, "yyyy-MM-dd", CultureInfo.InvariantCulture);

    private static ExcepcionCalendario NuevaExcepcion(int numero, DateOnly desde, DateOnly hasta, TipoExcepcion tipo, string motivo) => new()
    {
        Id = $"00000000-0000-4000-8000-20270000000{numero}", Desde = desde.ToDateTime(TimeOnly.MinValue),
        Hasta = hasta.ToDateTime(TimeOnly.MinValue), Tipo = tipo, Motivo = motivo
    };
}
