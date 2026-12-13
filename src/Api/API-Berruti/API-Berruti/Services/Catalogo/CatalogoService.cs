using API_Berruti.Data.Catalogo;
using API_Berruti.DTOs.Catalogo;
using API_Berruti.Models.Catalogo;
using API_Berruti.Repositories.Catalogo;

namespace API_Berruti.Services.Catalogo;

// Consulta de solo lectura del catálogo (FIN-001). Las reglas de calendario viven en CalendarioCatalogo.
public class CatalogoService(ICatalogoRepository repository) : ICatalogoService
{
    // FIN-017 S7: la nota vive en la transcripción publicada, no en la base. Se muestra solo mientras la vigencia guardada
    // coincida con la transcripción; si un administrador la cambió, la nota ya no describe ese dato.
    private static readonly Lazy<Dictionary<string, BloqueArchivo>> BloquesPublicados = new(() =>
        (HorariosPublicados.LeerRecurso().Bloques ?? []).ToDictionary(b => b.Clave));

    private static string? NotaVigencia(BloqueHorario bloque) =>
        BloquesPublicados.Value.TryGetValue(bloque.Clave, out var publicado) && publicado.NotaVigencia is not null &&
        publicado.VigenteHasta is not null && bloque.VigenteHasta?.ToString("yyyy-MM-dd") == publicado.VigenteHasta
            ? publicado.NotaVigencia : null;

    public async Task<CatalogoDto> ObtenerAsync()
    {
        var datos = CatalogoActivo.Filtrar(await repository.ObtenerAsync());
        var bloques = datos.Bloques.ToDictionary(b => b.Id);
        var compartidas = SalidasCompartidas.Resolver(datos.Rutas, datos.Salidas, datos.Horas);
        return new CatalogoDto
        {
            Bloques = datos.Bloques.OrderBy(b => b.Clave, StringComparer.Ordinal).Select(b => new BloqueCatalogoDto
            {
                Clave = b.Clave, Nombre = b.Nombre, Empresa = b.Empresa, FuenteUrl = b.FuenteUrl, NotaVigencia = NotaVigencia(b),
                VigenteDesde = b.VigenteDesde is null ? null : DateOnly.FromDateTime(b.VigenteDesde.Value),
                VigenteHasta = b.VigenteHasta is null ? null : DateOnly.FromDateTime(b.VigenteHasta.Value),
                Rutas = datos.Rutas.Where(r => r.BloqueId == b.Id).OrderBy(r => r.Clave, StringComparer.Ordinal)
                    .Select(r => Ruta(datos, r, compartidas)).ToList()
            }).ToList(),
            Feriados = datos.Feriados.OrderBy(f => f.Fecha)
                .Select(f => new FeriadoDto { Fecha = DateOnly.FromDateTime(f.Fecha), Nombre = f.Nombre }).ToList(),
            Excepciones = datos.Excepciones.OrderBy(e => e.Desde).Select(e => new ExcepcionDto
            {
                Bloque = e.BloqueId is not null && bloques.TryGetValue(e.BloqueId, out var bloque) ? bloque.Clave : null,
                Desde = DateOnly.FromDateTime(e.Desde), Hasta = DateOnly.FromDateTime(e.Hasta), Tipo = e.Tipo, Motivo = e.Motivo
            }).ToList()
        };
    }

    public async Task<SalidasDelDiaDto> SalidasDelDiaAsync(DateOnly fecha)
    {
        var datos = CatalogoActivo.Filtrar(await repository.ObtenerAsync());
        var dia = fecha.ToDateTime(TimeOnly.MinValue);
        // FIN-037: una salida absorbida muestra las horas de su portadora solo si esa portadora corre ese día (si no, la generación usa las propias).
        var bloquesPorId = datos.Bloques.ToDictionary(b => b.Id);
        var rutasPorId = datos.Rutas.ToDictionary(r => r.Id);
        var salidasPorId = datos.Salidas.ToDictionary(s => s.Id);
        bool PortadoraOpera(string portadoraId)
        {
            var salidaPortadora = salidasPorId[portadoraId];
            var resolucionPortadora = CalendarioCatalogo.Resolver(fecha, bloquesPorId[rutasPorId[salidaPortadora.RutaId].BloqueId], datos.Feriados, datos.Excepciones);
            return resolucionPortadora.Estado == EstadoDia.Opera && resolucionPortadora.Dias.Contains(salidaPortadora.Dias);
        }
        var compartidas = SalidasCompartidas.Resolver(datos.Rutas, datos.Salidas, datos.Horas)
            .Where(c => PortadoraOpera(c.Value)).ToDictionary(c => c.Key, c => c.Value);
        var resultado = new SalidasDelDiaDto { Fecha = fecha, Feriado = datos.Feriados.FirstOrDefault(f => f.Fecha.Date == dia)?.Nombre };
        foreach (var bloque in datos.Bloques.OrderBy(b => b.Clave, StringComparer.Ordinal))
        {
            var resolucion = CalendarioCatalogo.Resolver(fecha, bloque, datos.Feriados, datos.Excepciones);
            var salidas = datos.Rutas.Where(r => r.BloqueId == bloque.Id)
                .SelectMany(r => datos.Salidas.Where(s => s.RutaId == r.Id && resolucion.Dias.Contains(s.Dias))
                    .Select(s => new SalidaDelDiaDto { RutaClave = r.Clave, Ruta = r.Nombre, Familia = r.Familia, Salida = Salida(datos, r, s, compartidas) }))
                .OrderBy(s => s.Salida.Horas.First().Hora).ThenBy(s => s.RutaClave, StringComparer.Ordinal)
                .ToList();
            resultado.Bloques.Add(new BloqueDelDiaDto
            {
                Clave = bloque.Clave, Nombre = bloque.Nombre, Estado = resolucion.Estado, Motivo = resolucion.Motivo, Salidas = salidas
            });
        }
        return resultado;
    }

    private static RutaCatalogoDto Ruta(DatosCatalogo datos, RutaCatalogo ruta, IReadOnlyDictionary<string, string> compartidas) => new()
    {
        Clave = ruta.Clave, Familia = ruta.Familia, Nombre = ruta.Nombre,
        Paradas = ParadasDe(datos, ruta).Select(p => new ParadaRutaDto { Orden = p.Orden, ParadaId = p.ParadaId, Nombre = p.Nombre }).ToList(),
        Salidas = datos.Salidas.Where(s => s.RutaId == ruta.Id).Select(s => Salida(datos, ruta, s, compartidas))
            .OrderBy(s => s.Dias).ThenBy(s => s.Horas.First().Hora).ToList()
    };

    private static SalidaCatalogoDto Salida(DatosCatalogo datos, RutaCatalogo ruta, SalidaCatalogo salida, IReadOnlyDictionary<string, string> compartidas)
    {
        var nombres = ParadasDe(datos, ruta).ToDictionary(p => p.Orden, p => p.Nombre);
        var horas = datos.Horas.Where(h => h.SalidaId == salida.Id).OrderBy(h => h.Orden).ToList();
        if (compartidas.TryGetValue(salida.Id, out var portadoraId)) horas = HorasDePortadora(datos, salida, horas, portadoraId) ?? horas;
        return new SalidaCatalogoDto
        {
            Id = salida.Id, Dias = salida.Dias, Codigos = salida.Codigos, Nota = salida.Nota,
            Horas = horas.Select((h, i) => new HoraParadaDto
            {
                Orden = h.Orden, Parada = nombres.GetValueOrDefault(h.Orden, string.Empty),
                Hora = TimeOnly.FromTimeSpan(h.Hora), Aproximada = i > 0, Estimada = h.Estimada
            }).ToList()
        };
    }

    // FIN-037 (Diego: «≈09:55 (aproximada)»): una salida absorbida es el mismo ómnibus que su portadora, así que muestra las horas de la portadora
    // desde la parada compartida (las mismas que usa la búsqueda de itinerarios) en lugar de las que el equipo estimó para la ruta absorbida.
    // Cada parada absorbida toma la hora de la portadora en esa parada (conserva la marca Estimada de la portadora); la primera sigue siendo la publicada.
    // Devuelve null (se conservan las horas propias) si la portadora no tiene hora en alguna parada absorbida. No toca los datos guardados:
    // las tarifas estimadas se calculan con las horas propias y no cambian.
    private static List<HoraSalida>? HorasDePortadora(DatosCatalogo datos, SalidaCatalogo absorbida, List<HoraSalida> propias, string portadoraId)
    {
        var rutaAbsorbida = datos.Rutas.Single(r => r.Id == absorbida.RutaId);
        var rutaPortadora = datos.Rutas.Single(r => r.Id == datos.Salidas.Single(s => s.Id == portadoraId).RutaId);
        var paradasAbsorbida = datos.ParadasRuta.Where(p => p.RutaId == rutaAbsorbida.Id).OrderBy(p => p.Orden).ToList();
        var paradasPortadora = datos.ParadasRuta.Where(p => p.RutaId == rutaPortadora.Id).OrderBy(p => p.Orden).ToList();
        var horasPortadora = datos.Horas.Where(h => h.SalidaId == portadoraId).ToDictionary(h => h.Orden);
        var primera = propias.FirstOrDefault();
        if (primera is null) return null;
        var inicio = paradasPortadora.FindIndex(p => p.ParadaId == paradasAbsorbida[0].ParadaId && horasPortadora.TryGetValue(p.Orden, out var h) && !h.Estimada && h.Hora == primera.Hora);
        if (inicio < 0) return null;
        var resultado = new List<HoraSalida>();
        var cursor = inicio;
        foreach (var parada in paradasAbsorbida.Where(p => propias.Any(h => h.Orden == p.Orden)))
        {
            while (cursor < paradasPortadora.Count && paradasPortadora[cursor].ParadaId != parada.ParadaId) cursor++;
            if (cursor == paradasPortadora.Count || !horasPortadora.TryGetValue(paradasPortadora[cursor].Orden, out var hora)) return null;
            resultado.Add(new HoraSalida { SalidaId = absorbida.Id, Orden = parada.Orden, Hora = hora.Hora, Estimada = hora.Estimada });
        }
        return resultado;
    }

    private static IEnumerable<(int Orden, string ParadaId, string Nombre)> ParadasDe(DatosCatalogo datos, RutaCatalogo ruta)
    {
        var paradas = datos.Paradas.ToDictionary(p => p.Id);
        return datos.ParadasRuta.Where(p => p.RutaId == ruta.Id).OrderBy(p => p.Orden)
            .Select(p => (p.Orden, p.ParadaId, paradas.TryGetValue(p.ParadaId, out var parada) ? parada.Nombre : string.Empty));
    }
}
