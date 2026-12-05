using System.Globalization;
using System.Text.Json;
using API_Berruti.Models.Catalogo;
using API_Berruti.Models.Operational;

namespace API_Berruti.Data.Catalogo;

// Transcripción versionada del horario publicado (horarios-invierno-2026.json) y su conversión a entidades.
// Validar falla con todos los errores juntos: una transcripción inconsistente no se siembra a medias.
public static class HorariosPublicados
{
    public const string Recurso = "API_Berruti.Data.Catalogo.horarios-invierno-2026.json";

    private static readonly JsonSerializerOptions Opciones = new() { PropertyNameCaseInsensitive = true };

    public static ArchivoHorarios LeerRecurso()
    {
        using var flujo = typeof(HorariosPublicados).Assembly.GetManifestResourceStream(Recurso)
            ?? throw new InvalidOperationException($"No se encontró el recurso {Recurso}.");
        using var lector = new StreamReader(flujo);
        return Leer(lector.ReadToEnd());
    }

    public static ArchivoHorarios Leer(string json)
    {
        var archivo = JsonSerializer.Deserialize<ArchivoHorarios>(json, Opciones)
            ?? throw new InvalidOperationException("La transcripción de horarios está vacía.");
        var errores = Validar(archivo);
        if (errores.Count > 0)
            throw new InvalidOperationException("Transcripción de horarios inválida:" + Environment.NewLine + string.Join(Environment.NewLine, errores));
        return archivo;
    }

    public static List<string> Validar(ArchivoHorarios archivo)
    {
        var errores = new List<string>();
        if (string.IsNullOrWhiteSpace(archivo.Fuente?.Url)) errores.Add("Falta la URL de la fuente.");
        var leyenda = archivo.Leyenda ?? new Dictionary<string, string>();

        var feriados = archivo.Feriados ?? [];
        foreach (var f in feriados) if (!EsFecha(f.Fecha)) errores.Add($"Feriado con fecha inválida: {f.Fecha}.");
        foreach (var g in feriados.GroupBy(f => f.Fecha).Where(g => g.Count() > 1)) errores.Add($"Feriado repetido: {g.Key}.");

        foreach (var e in archivo.Excepciones ?? [])
        {
            if (!EsFecha(e.Desde) || !EsFecha(e.Hasta)) errores.Add($"Excepción con fecha inválida: {e.Desde}–{e.Hasta}.");
            else if (Fecha(e.Hasta) < Fecha(e.Desde)) errores.Add($"Excepción con rango invertido: {e.Desde}–{e.Hasta}.");
            if (!Enum.TryParse<TipoExcepcion>(e.Tipo, out _)) errores.Add($"Excepción con tipo desconocido: {e.Tipo}.");
            if (string.IsNullOrWhiteSpace(e.Motivo)) errores.Add($"Excepción sin motivo: {e.Desde}.");
            if (e.Bloque is not null && (archivo.Bloques ?? []).All(b => b.Clave != e.Bloque)) errores.Add($"Excepción de un bloque inexistente: {e.Bloque}.");
        }

        var bloques = archivo.Bloques ?? [];
        if (bloques.Count == 0) errores.Add("La transcripción no tiene bloques.");
        foreach (var g in bloques.GroupBy(b => b.Clave).Where(g => g.Count() > 1)) errores.Add($"Bloque repetido: {g.Key}.");
        var rutas = bloques.SelectMany(b => b.Rutas ?? []).ToList();
        foreach (var g in rutas.GroupBy(r => r.Clave).Where(g => g.Count() > 1)) errores.Add($"Ruta repetida: {g.Key}.");

        foreach (var bloque in bloques)
        {
            if (string.IsNullOrWhiteSpace(bloque.Clave) || string.IsNullOrWhiteSpace(bloque.Nombre)) errores.Add("Bloque sin clave o nombre.");
            if (bloque.VigenteDesde is not null && !EsFecha(bloque.VigenteDesde)) errores.Add($"{bloque.Clave}: vigencia desde inválida.");
            if (bloque.VigenteHasta is not null && !EsFecha(bloque.VigenteHasta)) errores.Add($"{bloque.Clave}: vigencia hasta inválida.");
            if (EsFecha(bloque.VigenteDesde) && EsFecha(bloque.VigenteHasta) && Fecha(bloque.VigenteHasta!) < Fecha(bloque.VigenteDesde!))
                errores.Add($"{bloque.Clave}: vigencia invertida.");
            if ((bloque.Rutas ?? []).Count == 0) errores.Add($"{bloque.Clave}: el bloque no tiene rutas.");

            foreach (var ruta in bloque.Rutas ?? [])
            {
                var paradas = ruta.Paradas ?? [];
                if (string.IsNullOrWhiteSpace(ruta.Clave) || string.IsNullOrWhiteSpace(ruta.Familia) || string.IsNullOrWhiteSpace(ruta.Nombre))
                    errores.Add($"{bloque.Clave}: ruta sin clave, familia o nombre.");
                if (paradas.Count < 2) errores.Add($"{ruta.Clave}: una ruta necesita al menos dos paradas.");
                if (paradas.Any(string.IsNullOrWhiteSpace)) errores.Add($"{ruta.Clave}: parada sin nombre.");
                for (var i = 1; i < paradas.Count; i++)
                    if (paradas[i] == paradas[i - 1]) errores.Add($"{ruta.Clave}: parada repetida de forma consecutiva ({paradas[i]}).");
                if ((ruta.Salidas ?? []).Count == 0) errores.Add($"{ruta.Clave}: la ruta no tiene salidas.");

                foreach (var (salida, indice) in (ruta.Salidas ?? []).Select((s, i) => (s, i + 1)))
                {
                    var donde = $"{ruta.Clave} salida {indice}";
                    if (!Enum.TryParse<DiasOperacion>(salida.Dias, out _)) errores.Add($"{donde}: tipo de día desconocido ({salida.Dias}).");
                    var horas = salida.Horas ?? [];
                    if (horas.Count != paradas.Count) { errores.Add($"{donde}: tiene {horas.Count} horas para {paradas.Count} paradas."); continue; }
                    if (horas[0] is null) errores.Add($"{donde}: la primera parada debe tener la hora de salida publicada.");
                    TimeSpan? anterior = null;
                    foreach (var texto in horas.Where(h => h is not null))
                    {
                        if (!TimeSpan.TryParseExact(texto, @"hh\:mm", CultureInfo.InvariantCulture, out var hora)) { errores.Add($"{donde}: hora inválida ({texto})."); continue; }
                        if (anterior is not null && hora <= anterior) errores.Add($"{donde}: las horas deben crecer a lo largo de la ruta ({texto}).");
                        anterior = hora;
                    }
                    foreach (var codigo in (salida.Codigos ?? string.Empty).Split('-', StringSplitOptions.RemoveEmptyEntries))
                        if (!leyenda.ContainsKey(codigo)) errores.Add($"{donde}: código fuera de la leyenda ({codigo}).");
                }
            }
        }
        return errores;
    }

    // Convierte la transcripción en entidades. Reutiliza las paradas existentes por nombre y crea las faltantes.
    public static CatalogoSembrado Construir(ArchivoHorarios archivo, IEnumerable<Parada> paradasExistentes)
    {
        var paradas = paradasExistentes.ToDictionary(p => p.Nombre, StringComparer.Ordinal);
        var nuevas = new List<Parada>();
        Parada ObtenerParada(string nombre)
        {
            if (paradas.TryGetValue(nombre, out var existente)) return existente;
            var parada = new Parada { Nombre = nombre };
            paradas[nombre] = parada;
            nuevas.Add(parada);
            return parada;
        }

        var resultado = new CatalogoSembrado { ParadasNuevas = nuevas };
        var bloquesPorClave = new Dictionary<string, BloqueHorario>();
        foreach (var b in archivo.Bloques ?? [])
        {
            var bloque = new BloqueHorario
            {
                Clave = b.Clave, Nombre = b.Nombre, Empresa = b.Empresa ?? string.Empty,
                VigenteDesde = b.VigenteDesde is null ? null : Fecha(b.VigenteDesde),
                VigenteHasta = b.VigenteHasta is null ? null : Fecha(b.VigenteHasta),
                FuenteUrl = archivo.Fuente?.Url ?? string.Empty
            };
            bloquesPorClave[b.Clave] = bloque;
            resultado.Bloques.Add(bloque);
            foreach (var r in b.Rutas ?? [])
            {
                var ruta = new RutaCatalogo { BloqueId = bloque.Id, Clave = r.Clave, Familia = r.Familia, Nombre = r.Nombre };
                if (VehiculosPorRuta.Asientos.TryGetValue(r.Clave, out var asientos)) ruta.VehiculoId = Vehiculo.IdPara(asientos);
                resultado.Rutas.Add(ruta);
                foreach (var (nombre, orden) in (r.Paradas ?? []).Select((n, i) => (n, i + 1)))
                    resultado.ParadasRuta.Add(new ParadaRuta { RutaId = ruta.Id, Orden = orden, ParadaId = ObtenerParada(nombre).Id });
                foreach (var s in r.Salidas ?? [])
                {
                    var salida = new SalidaCatalogo { RutaId = ruta.Id, Dias = Enum.Parse<DiasOperacion>(s.Dias), Codigos = s.Codigos, Nota = s.Nota };
                    resultado.Salidas.Add(salida);
                    foreach (var (texto, orden) in (s.Horas ?? []).Select((h, i) => (h, i + 1)).Where(x => x.h is not null))
                        resultado.Horas.Add(new HoraSalida
                        {
                            SalidaId = salida.Id, Orden = orden,
                            Hora = TimeSpan.ParseExact(texto!, @"hh\:mm", CultureInfo.InvariantCulture)
                        });
                }
            }
        }
        // FIN-017 S6: completa las horas que el horario no informa; la transcripción no cambia, la estimación se calcula acá y se marca.
        var estimacion = EstimadorHoras.Estimar(resultado.Rutas, resultado.ParadasRuta, resultado.Salidas, resultado.Horas, DuracionesReferencia.Minutos);
        resultado.Horas.AddRange(estimacion.Horas);
        resultado.RutasSinReferencia.AddRange(estimacion.RutasSinReferencia);
        resultado.Feriados.AddRange((archivo.Feriados ?? []).Select(f => new Feriado { Fecha = Fecha(f.Fecha), Nombre = f.Nombre }));
        resultado.Excepciones.AddRange((archivo.Excepciones ?? []).Select(e => new ExcepcionCalendario
        {
            BloqueId = e.Bloque is null ? null : bloquesPorClave[e.Bloque].Id,
            Desde = Fecha(e.Desde), Hasta = Fecha(e.Hasta), Tipo = Enum.Parse<TipoExcepcion>(e.Tipo), Motivo = e.Motivo
        }));
        return resultado;
    }

    private static bool EsFecha(string? texto) =>
        DateTime.TryParseExact(texto, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out _);

    private static DateTime Fecha(string texto) =>
        DateTime.ParseExact(texto, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None);
}

// FIN-002 / FIN-017 S4: vehículo (cantidad de asientos) de cada ruta del catálogo. Es una decisión del equipo aprobada por Diego,
// no parte del horario publicado: por eso no vive en la transcripción JSON, que no contiene campos de flota.
public static class VehiculosPorRuta
{
    public static IReadOnlyDictionary<string, int> Asientos { get; } = new Dictionary<string, int>
    {
        ["NP-COL"] = 46, ["NP-COL-P"] = 46, ["COL-NP"] = 46, ["COL-NP-P"] = 46,
        ["CAR-MER"] = 42, ["MER-CAR"] = 42,
        ["OMB-RAD"] = 28, ["CON-RAD"] = 28,
        ["NP-CAR"] = 28, ["NP-CAR-P"] = 28, ["CAR-NP"] = 28, ["CAR-NP-P"] = 28,
        ["NP-AGR"] = 28, ["AGR-NP"] = 28
    };

    // La salida demo Radial → Colonia (FIN-017 S4) usa un vehículo de 46 asientos.
    // Debe coincidir con EscenarioOperativoDemo.AsientosVehiculoDemo (las suites de prueba compilan uno sin el otro).
    public const int AsientosDemoRadialColonia = 46;

    // Errores del mapa frente a las rutas de la transcripción: rutas sin vehículo, rutas inexistentes o configuraciones no soportadas.
    public static List<string> Validar(ArchivoHorarios archivo)
    {
        var claves = (archivo.Bloques ?? []).SelectMany(b => b.Rutas ?? []).Select(r => r.Clave).ToList();
        var errores = claves.Where(c => !Asientos.ContainsKey(c)).Select(c => $"{c}: la ruta no tiene vehículo asignado.").ToList();
        foreach (var (clave, asientos) in Asientos)
        {
            if (!claves.Contains(clave)) errores.Add($"Vehículo asignado a una ruta inexistente: {clave}.");
            if (!Vehiculo.ConfiguracionesSoportadas.Contains(asientos)) errores.Add($"{clave}: configuración de {asientos} asientos no soportada.");
        }
        return errores;
    }
}

// FIN-017 T11 (Diego, L34: «Es el mismo ómnibus»): salidas publicadas en dos hojas del horario que son un único ómnibus.
// La salida absorbida (ruta + hora de salida + tipos de día) no genera una Salida propia: sus pares de paradas ya los genera la salida
// que la porta (una Salida, un inventario de asientos, el vehículo de la ruta portadora). El horario publicado sigue mostrando las dos.
// Lista explícita y confirmada por Diego, no una heurística: otras salidas parecidas no se unifican sin su confirmación.
// `Validar` (y las pruebas) comprueban contra la transcripción que cada entrada existe y que sus paradas son una subsecuencia de la portadora.
public sealed record SalidaCompartida(string RutaAbsorbida, string RutaPortadora, string Hora, IReadOnlyList<DiasOperacion> Dias);

public static class SalidasCompartidas
{
    public static IReadOnlyList<SalidaCompartida> Lista { get; } =
    [
        // Nueva Palmira → Carmelo es el mismo ómnibus que Nueva Palmira → Colonia a la misma hora y tipo de día (Carmelo es su segunda parada).
        // 05:20 (L34: «Es el mismo ómnibus») y el resto (L36: «Es el mismo obmnibus q pasa y para en carmelo»).
        // Quedan propias las salidas de 21:10 (lunes a viernes y sábados), sin salida de Nueva Palmira → Colonia a esa hora.
        new("NP-CAR", "NP-COL", "05:20", [DiasOperacion.LunesAViernes, DiasOperacion.Sabados]),
        new("NP-CAR", "NP-COL", "06:55", [DiasOperacion.LunesAViernes]),
        new("NP-CAR", "NP-COL", "09:40", [DiasOperacion.LunesAViernes]),
        new("NP-CAR", "NP-COL", "11:05", [DiasOperacion.LunesAViernes, DiasOperacion.Sabados, DiasOperacion.DomingosYFeriados]),
        new("NP-CAR", "NP-COL", "12:30", [DiasOperacion.LunesAViernes]),
        new("NP-CAR", "NP-COL", "13:30", [DiasOperacion.LunesAViernes]),
        new("NP-CAR", "NP-COL", "16:25", [DiasOperacion.LunesAViernes, DiasOperacion.Sabados]),
        new("NP-CAR", "NP-COL", "17:15", [DiasOperacion.DomingosYFeriados]),
        new("NP-CAR", "NP-COL", "18:00", [DiasOperacion.LunesAViernes]),
        new("NP-CAR", "NP-COL", "19:20", [DiasOperacion.LunesAViernes, DiasOperacion.Sabados, DiasOperacion.DomingosYFeriados]),
        // Nueva Palmira → Carmelo, por Polancos 07:45 es el ómnibus de Nueva Palmira → Colonia, por Polancos 07:45.
        new("NP-CAR-P", "NP-COL-P", "07:45", [DiasOperacion.LunesAViernes, DiasOperacion.Sabados, DiasOperacion.DomingosYFeriados])
    ];

    // Salida del catálogo absorbida → salida del catálogo que la porta (mismo tipo de día y misma hora de salida), sobre el catálogo dado.
    public static Dictionary<string, string> Resolver(IEnumerable<RutaCatalogo> rutas, IEnumerable<SalidaCatalogo> salidas, IEnumerable<HoraSalida> horas)
    {
        var rutasPorClave = rutas.ToDictionary(r => r.Clave);
        var salidasLista = salidas.ToList();
        var primeraHora = horas.Where(h => h.Orden == 1).ToDictionary(h => h.SalidaId, h => h.Hora);
        string? Buscar(string ruta, string hora, DiasOperacion dias) =>
            rutasPorClave.TryGetValue(ruta, out var r)
                ? salidasLista.FirstOrDefault(s => s.RutaId == r.Id && s.Dias == dias && primeraHora.TryGetValue(s.Id, out var h) && h == TimeSpan.ParseExact(hora, @"hh\:mm", CultureInfo.InvariantCulture))?.Id
                : null;

        var resultado = new Dictionary<string, string>();
        foreach (var compartida in Lista)
            foreach (var dias in compartida.Dias)
            {
                var absorbida = Buscar(compartida.RutaAbsorbida, compartida.Hora, dias);
                var portadora = Buscar(compartida.RutaPortadora, compartida.Hora, dias);
                if (absorbida is not null && portadora is not null) resultado[absorbida] = portadora;
            }
        return resultado;
    }

    // Errores de la lista frente a la transcripción: una entrada que no encuentra su salida absorbida o la que la porta, o cuyas paradas
    // absorbidas no son una subsecuencia ordenada de las de la portadora, dejaría tramos sin servicio.
    public static List<string> Validar(ArchivoHorarios archivo)
    {
        var errores = new List<string>();
        var rutas = (archivo.Bloques ?? []).SelectMany(b => b.Rutas ?? []).ToDictionary(r => r.Clave);
        foreach (var c in Lista)
            foreach (var dias in c.Dias)
            {
                RutaArchivo? absorbida = rutas.GetValueOrDefault(c.RutaAbsorbida), portadora = rutas.GetValueOrDefault(c.RutaPortadora);
                var a = absorbida?.Salidas?.FirstOrDefault(s => s.Dias == dias.ToString() && s.Horas?.FirstOrDefault() == c.Hora);
                var p = portadora?.Salidas?.FirstOrDefault(s => s.Dias == dias.ToString() && s.Horas?.FirstOrDefault() == c.Hora);
                if (a is null || p is null) { errores.Add($"Salida compartida {c.RutaAbsorbida} {c.Hora} {dias}: no se encuentra en la transcripción."); continue; }
                var paradas = portadora!.Paradas!.GetEnumerator();
                if (!absorbida!.Paradas!.All(x => { while (paradas.MoveNext()) if (paradas.Current == x) return true; return false; }))
                    errores.Add($"Salida compartida {c.RutaAbsorbida} {c.Hora} {dias}: sus paradas no son una subsecuencia de las de {c.RutaPortadora}.");
            }
        return errores;
    }
}

public class CatalogoSembrado
{
    public List<Parada> ParadasNuevas { get; init; } = [];
    public List<BloqueHorario> Bloques { get; } = [];
    public List<RutaCatalogo> Rutas { get; } = [];
    public List<ParadaRuta> ParadasRuta { get; } = [];
    public List<SalidaCatalogo> Salidas { get; } = [];
    public List<HoraSalida> Horas { get; } = [];
    // Claves de las rutas con horas sin publicar que no se pudieron estimar por falta de referencia (FIN-017 S6).
    // Se calculan con EstimadorHoras al construir; las horas estimadas se agregan a Horas con Estimada = true.
    public List<string> RutasSinReferencia { get; } = [];
    public List<Feriado> Feriados { get; } = [];
    public List<ExcepcionCalendario> Excepciones { get; } = [];
}

public class ArchivoHorarios
{
    public FuenteHorarios? Fuente { get; set; }
    public Dictionary<string, string>? Leyenda { get; set; }
    public List<FeriadoArchivo>? Feriados { get; set; }
    public List<ExcepcionArchivo>? Excepciones { get; set; }
    public List<BloqueArchivo>? Bloques { get; set; }
}

public class FuenteHorarios
{
    public string? Url { get; set; }
    public string? Titulo { get; set; }
    public string? Consultada { get; set; }
    public string? Nota { get; set; }
}

public class FeriadoArchivo
{
    public string Fecha { get; set; } = string.Empty;
    public string Nombre { get; set; } = string.Empty;
}

public class ExcepcionArchivo
{
    public string? Bloque { get; set; }
    public string Desde { get; set; } = string.Empty;
    public string Hasta { get; set; } = string.Empty;
    public string Tipo { get; set; } = string.Empty;
    public string Motivo { get; set; } = string.Empty;
}

public class BloqueArchivo
{
    public string Clave { get; set; } = string.Empty;
    public string Nombre { get; set; } = string.Empty;
    public string? Empresa { get; set; }
    public string? VigenteDesde { get; set; }
    public string? VigenteHasta { get; set; }
    // Marks a validity the team decided without confirmation in the published source.
    public string? NotaVigencia { get; set; }
    public List<RutaArchivo>? Rutas { get; set; }
}

public class RutaArchivo
{
    public string Clave { get; set; } = string.Empty;
    public string Familia { get; set; } = string.Empty;
    public string Nombre { get; set; } = string.Empty;
    public List<string>? Paradas { get; set; }
    public List<SalidaArchivo>? Salidas { get; set; }
}

public class SalidaArchivo
{
    public string Dias { get; set; } = string.Empty;
    public List<string?>? Horas { get; set; }
    public string? Codigos { get; set; }
    public string? Nota { get; set; }
}
