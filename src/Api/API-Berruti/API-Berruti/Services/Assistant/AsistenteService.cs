using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using API_Berruti.DTOs.Assistant;
using API_Berruti.DTOs.Operational;
using API_Berruti.Models.Assistant;
using API_Berruti.Models.Operational;
using API_Berruti.Repositories.Assistant;
using API_Berruti.Repositories.Operational;
using API_Berruti.Security.Authentication;
using API_Berruti.Services.Location;
using API_Berruti.Services.Operational;

namespace API_Berruti.Services.Assistant;

// FIN-022: arma el contexto del modelo con el catálogo de hoy y mañana, llama a OpenRouter, verifica las sugerencias
// de viaje contra la búsqueda real y guarda pregunta y respuesta juntas solo si hubo respuesta válida.
public partial class AsistenteService(
    IMensajesAsistenteRepository mensajes,
    IBusquedaItinerariosRepository catalogo,
    IItinerariosService itinerarios,
    IOpenRouterService openRouter,
    TimeProvider reloj,
    ParametrosUbicacion parametros) : IAsistenteService
{
    private const int MensajesDeContexto = 10;
    private const int MaximoSugerencias = 3;
    // Tope de búsquedas por respuesta: un texto con muchas marcas no multiplica consultas al catálogo.
    private const int MaximoBusquedas = 6;
    private const string RolPasajero = "pasajero";
    private const string RolAsistente = "asistente";
    private const string TextoSoloSugerencias = "Estas son las opciones que encontré:";
    private const string NoDisponible = "El asistente no está disponible.";

    [GeneratedRegex(@"\[\[.*?\]\]", RegexOptions.Singleline)]
    private static partial Regex Marcas();
    [GeneratedRegex(@"\[\[VIAJE\s+(\S+)\s+(\S+)\s+(\d{4}-\d{2}-\d{2})\s+(\d{2}:\d{2})\s*\]\]", RegexOptions.IgnoreCase)]
    private static partial Regex MarcaViaje();
    // Código interno de parada seguido de su nombre («P2 Carmelo»): el pasajero solo ve el nombre.
    [GeneratedRegex(@"\bP\d{1,3}\s+(?=\p{Lu})")]
    private static partial Regex CodigoParada();
    [GeneratedRegex(@"\*\*|__|`")]
    private static partial Regex Markdown();
    // Hora de salida nombrada en el texto; se ignora la que sigue a otra hora y un guion (llegada de un rango «07:30–09:10»),
    // pero no la de una viñeta «- 07:30».
    [GeneratedRegex(@"(?<!\d\s?[–\-]\s?)\b(\d{1,2}):(\d{2})\b")]
    private static partial Regex HoraNombrada();
    // L13: una hora precedida por «llega a las», «llegando a las», «llegada 09:00» o «hasta las» es una llegada.
    [GeneratedRegex(@"(?:\blleg\w*|\bhasta)\s+(?:a\s+)?(?:las?\s+)?$", RegexOptions.IgnoreCase)]
    private static partial Regex LlegadaPrevia();
    [GeneratedRegex(@"(?<=\S)[ \t]{2,}(?=\S)")]
    private static partial Regex EspaciosRepetidos();
    [GeneratedRegex(@"\n{3,}")]
    private static partial Regex LineasEnBlancoRepetidas();

    public async Task<RespuestaAsistenteDto> EnviarAsync(string pasajeroId, PreguntaAsistenteDto pregunta, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(pasajeroId)) throw new ArgumentException("El pasajero es obligatorio.");
        if (pregunta is null || pregunta.ConversacionId == Guid.Empty) throw new ArgumentException("La conversación es obligatoria.");
        var texto = (pregunta.Pregunta ?? string.Empty).Trim();
        if (texto.Length < 2) throw new ArgumentException("La pregunta debe tener al menos 2 caracteres.");

        var propietario = await mensajes.ObtenerPropietarioAsync(pregunta.ConversacionId, cancellationToken);
        if (propietario is not null && propietario != pasajeroId) throw new KeyNotFoundException("La conversación no existe.");
        var previos = propietario is null ? [] : await mensajes.ListarAsync(pregunta.ConversacionId, pasajeroId, cancellationToken);

        var ahoraUtc = PoliticaSesion.AhoraUtc(reloj);
        var ahora = TimeZoneInfo.ConvertTimeFromUtc(ahoraUtc, parametros.ZonaHoraria);
        var paradas = (await catalogo.ListarParadasAsync()).OrderBy(p => p.Nombre, StringComparer.Ordinal).ThenBy(p => p.Id, StringComparer.Ordinal).ToList();
        var codigos = paradas.Select((p, i) => (Codigo: $"P{i + 1}", Parada: p)).ToDictionary(x => x.Codigo, x => x.Parada, StringComparer.OrdinalIgnoreCase);

        var viaje = await DetectarViajeAsync(texto, previos, paradas, ahora);
        var paraModelo = new List<MensajeModelo> { new("system", await ArmarSistemaAsync(ahora, codigos, viaje)) };
        paraModelo.AddRange(previos.TakeLast(MensajesDeContexto).Select(m => new MensajeModelo(m.Rol == RolAsistente ? "assistant" : "user", m.Contenido)));
        paraModelo.Add(new MensajeModelo("user", texto));

        var bruto = await openRouter.ResponderAsync(paraModelo, cancellationToken);

        var sugerencias = await VerificarSugerenciasAsync(bruto, codigos, ahora, cancellationToken);
        var limpio = Normalizar(CodigoParada().Replace(Markdown().Replace(Marcas().Replace(bruto, ""), ""), ""));
        AgregarPorHora(sugerencias, limpio, viaje);
        if (limpio.Length == 0)
        {
            if (sugerencias.Count == 0) throw new AsistenteNoDisponibleException(NoDisponible);
            limpio = TextoSoloSugerencias;
        }

        // La llamada al modelo tarda: si otro pasajero inició esta conversación entretanto, no se escribe en ella.
        var propietarioFinal = await mensajes.ObtenerPropietarioAsync(pregunta.ConversacionId, cancellationToken);
        if (propietarioFinal is not null && propietarioFinal != pasajeroId) throw new KeyNotFoundException("La conversación no existe.");

        await mensajes.AgregarParAsync(
            Nuevo(pregunta.ConversacionId, pasajeroId, RolPasajero, texto, ahoraUtc),
            Nuevo(pregunta.ConversacionId, pasajeroId, RolAsistente, limpio, ahoraUtc), cancellationToken);
        return new RespuestaAsistenteDto { ConversacionId = pregunta.ConversacionId, Respuesta = limpio, Sugerencias = sugerencias };
    }

    public async Task<IReadOnlyList<MensajeAsistenteDto>> HistorialAsync(string pasajeroId, Guid conversacionId, CancellationToken cancellationToken = default)
    {
        if (conversacionId == Guid.Empty) throw new ArgumentException("La conversación es obligatoria.");
        var propietario = await mensajes.ObtenerPropietarioAsync(conversacionId, cancellationToken);
        if (propietario is null || propietario != pasajeroId) throw new KeyNotFoundException("La conversación no existe.");
        return (await mensajes.ListarAsync(conversacionId, pasajeroId, cancellationToken))
            .Select(m => new MensajeAsistenteDto { Rol = m.Rol, Contenido = m.Contenido, Fecha = m.FechaUtc }).ToList();
    }

    private static MensajeAsistente Nuevo(Guid conversacionId, string pasajeroId, string rol, string contenido, DateTime fechaUtc) =>
        new() { ConversacionId = conversacionId, PasajeroId = pasajeroId, Rol = rol, Contenido = contenido, FechaUtc = fechaUtc };

    // Quita espacios sobrantes que dejan las marcas y colapsa líneas en blanco consecutivas.
    private static string Normalizar(string texto)
    {
        var lineas = texto.Replace("\r\n", "\n").Split('\n').Select(l => EspaciosRepetidos().Replace(l.Trim(), " "));
        return LineasEnBlancoRepetidas().Replace(string.Join("\n", lineas), "\n\n").Trim();
    }

    private async Task<string> ArmarSistemaAsync(DateTime ahora, Dictionary<string, Parada> codigos, ViajeDetectado? viaje)
    {
        var porId = codigos.ToDictionary(c => c.Value.Id, c => c.Key, StringComparer.Ordinal);
        var tramos = (await catalogo.ListarTramosAsync()).ToDictionary(t => t.Id);
        var hoy = ahora.Date;
        var servicios = (await catalogo.ListarServiciosAsync(hoy, hoy.AddDays(2))).Where(s => s.Salida > ahora).OrderBy(s => s.Salida).ToList();
        var estimadas = (await catalogo.ListarHorasEstimadasAsync(servicios.Select(s => s.SalidaCatalogoId).OfType<string>().Distinct().ToList())).ToHashSet();

        var texto = new StringBuilder();
        texto.AppendLine("Sos el asistente de una empresa de ómnibus. Respondé en español rioplatense neutro, breve y amable.");
        texto.AppendLine("Respondé solo con los datos de abajo (paradas, horarios y tarifas). Nunca inventes horarios ni precios.");
        texto.AppendLine("Si no hay un viaje que sirva, decilo con claridad y ofrecé las salidas más cercanas que figuren abajo.");
        texto.AppendLine("Se puede viajar con transbordo: combinar dos tramos en la misma parada, con 5 a 30 minutos de espera entre uno y otro.");
        texto.AppendLine("Recordá al pasajero que confirme el viaje en «Buscar itinerario». No pidas datos personales.");
        texto.AppendLine("Para sugerir un viaje concreto, agregá al final de la respuesta [[VIAJE <origen> <destino> <yyyy-MM-dd> <HH:mm>]] con los códigos de parada, la fecha y la hora de salida exactas de los datos (máximo 3).");
        texto.AppendLine("Agregá una marca por cada salida que recomiendes; sin marca el pasajero no puede comprarla desde el chat.");
        texto.AppendLine("Nunca muestres los códigos de parada (P1, P2...) en el texto: nombrá las paradas por su nombre y usá los códigos solo dentro de las marcas.");
        texto.AppendLine("Si una tarifa u horario dice (estimado), aclaralo en la respuesta.");
        texto.AppendLine("Escribí texto plano, sin Markdown ni asteriscos. Un transbordo solo vale si la segunda salida es posterior a la llegada de la primera.");
        texto.AppendLine("Si abajo hay «Itinerarios reales» del viaje que pregunta el pasajero, respondé con esos (ya incluyen transbordos válidos) y nombrá cada hora de salida tal como figura.");
        texto.AppendLine();
        texto.AppendLine(string.Create(CultureInfo.InvariantCulture, $"Hoy es {ahora:yyyy-MM-dd} y son las {ahora:HH:mm} (hora local). Mañana es {hoy.AddDays(1):yyyy-MM-dd}."));
        if (viaje is not null) AgregarItinerarios(texto, viaje);
        texto.AppendLine();
        texto.AppendLine("Paradas:");
        foreach (var (codigo, parada) in codigos.OrderBy(c => int.Parse(c.Key[1..], CultureInfo.InvariantCulture)))
            texto.AppendLine($"{codigo} {parada.Nombre}");

        // L12: con un viaje detectado, la grilla general distrae al modelo (tomaba horarios de otros tramos): solo van sus itinerarios.
        if (viaje is not null) return texto.ToString().TrimEnd();

        texto.AppendLine();
        texto.AppendLine("Salidas disponibles (hora local, tarifa en pesos):");
        var hayServicios = false;
        string? ejemplo = null;
        for (var dia = hoy; dia < hoy.AddDays(2); dia = dia.AddDays(1))
        {
            var tarifas = (await catalogo.ListarTarifasVigentesAsync(dia))
                .Where(t => t.VigenteDesde.Date <= dia && t.VigenteHasta.Date >= dia)
                .GroupBy(t => t.TramoId)
                .ToDictionary(g => g.Key, g => g.OrderByDescending(t => t.VigenteDesde).ThenBy(t => t.Id, StringComparer.Ordinal).First());
            var delDia = servicios.Where(s => s.Salida.Date == dia && tramos.ContainsKey(s.TramoId) && tarifas.ContainsKey(s.TramoId)
                && porId.ContainsKey(tramos[s.TramoId].OrigenId) && porId.ContainsKey(tramos[s.TramoId].DestinoId)).ToList();
            if (delDia.Count == 0) continue;
            hayServicios = true;
            texto.AppendLine(dia.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
            foreach (var grupo in delDia.GroupBy(s => s.TramoId))
            {
                var tramo = tramos[grupo.Key];
                var tarifa = tarifas[grupo.Key];
                foreach (var s in grupo)
                {
                    var horaEstimada = EsEstimada(estimadas, s, s.OrdenEmbarque) || EsEstimada(estimadas, s, s.OrdenDesembarque);
                    texto.Append(CultureInfo.InvariantCulture, $"{porId[tramo.OrigenId]} {codigos[porId[tramo.OrigenId]].Nombre} → {porId[tramo.DestinoId]} {codigos[porId[tramo.DestinoId]].Nombre}: ")
                        .Append(CultureInfo.InvariantCulture, $"{s.Salida:HH:mm}–{s.Llegada:HH:mm} ${Importe(tarifa.Importe)}");
                    if (tarifa.Estimada || horaEstimada) texto.Append(" (estimado)");
                    texto.AppendLine();
                    // El ejemplo de marca usa una salida real, de mañana si la hay (las consultas suelen ser para mañana).
                    if (ejemplo is null || (dia > hoy && ejemplo.Contains(hoy.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), StringComparison.Ordinal)))
                        ejemplo = string.Create(CultureInfo.InvariantCulture, $"[[VIAJE {porId[tramo.OrigenId]} {porId[tramo.DestinoId]} {s.Salida:yyyy-MM-dd} {s.Salida:HH:mm}]]");
                }
            }
        }
        if (!hayServicios) texto.AppendLine("No hay salidas disponibles para hoy ni mañana.");
        else
        {
            texto.AppendLine();
            texto.AppendLine($"Ejemplo de marca para recomendar una de estas salidas: {ejemplo}");
        }
        return texto.ToString().TrimEnd();
    }

    private static bool EsEstimada(HashSet<(string SalidaId, int Orden)> estimadas, Servicio s, int? orden) =>
        s.SalidaCatalogoId is not null && orden is not null && estimadas.Contains((s.SalidaCatalogoId, orden.Value));

    private static string Importe(decimal importe) =>
        importe % 1 == 0 ? importe.ToString("0", CultureInfo.InvariantCulture) : importe.ToString("0.00", CultureInfo.InvariantCulture);

    // Una sugerencia sobrevive solo si existe en la búsqueda real: códigos válidos, hoy o mañana, salida futura con esa hora exacta.
    private async Task<List<SugerenciaViajeDto>> VerificarSugerenciasAsync(string texto, Dictionary<string, Parada> codigos, DateTime ahora, CancellationToken cancellationToken)
    {
        var resultado = new List<SugerenciaViajeDto>();
        var vistas = new HashSet<string>(StringComparer.Ordinal);
        var busquedas = 0;
        foreach (Match marca in MarcaViaje().Matches(texto))
        {
            if (resultado.Count >= MaximoSugerencias || busquedas >= MaximoBusquedas) break;
            cancellationToken.ThrowIfCancellationRequested();
            if (!codigos.TryGetValue(marca.Groups[1].Value, out var origen) || !codigos.TryGetValue(marca.Groups[2].Value, out var destino)) continue;
            if (!DateOnly.TryParseExact(marca.Groups[3].Value, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var fecha)) continue;
            if (!TimeOnly.TryParseExact(marca.Groups[4].Value, "HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out var hora)) continue;
            var hoy = DateOnly.FromDateTime(ahora);
            if (fecha != hoy && fecha != hoy.AddDays(1)) continue;
            if (!vistas.Add($"{origen.Id}|{destino.Id}|{fecha:yyyy-MM-dd}|{hora:HH:mm}")) continue;

            busquedas++;
            IReadOnlyList<ItinerarioDto> encontrados;
            try { encontrados = await itinerarios.BuscarAsync(origen.Id, destino.Id, fecha); }
            catch (Exception error) when (error is ArgumentException or KeyNotFoundException) { continue; }

            var itinerario = encontrados.FirstOrDefault(i => i.Salida > ahora && i.Salida.Hour == hora.Hour && i.Salida.Minute == hora.Minute);
            if (itinerario is null) continue;
            resultado.Add(Sugerencia(origen, destino, fecha, itinerario));
        }
        return resultado;
    }

    // ---------- L11: viaje detectado en la conversación ----------

    private sealed record ViajeDetectado(Parada Origen, Parada Destino, DateOnly Fecha, IReadOnlyList<ItinerarioDto> Itinerarios);

    // Busca, de la pregunta nueva hacia atrás, el último mensaje del pasajero que nombra dos paradas: así «¿y más tarde?»
    // sigue hablando del mismo viaje. El día es mañana si se dice «mañana» (no «de la mañana»); si no, hoy.
    private async Task<ViajeDetectado?> DetectarViajeAsync(string pregunta, IEnumerable<MensajeAsistente> previos, List<Parada> paradas, DateTime ahora)
    {
        var hoy = DateOnly.FromDateTime(ahora);
        var textos = new[] { pregunta }.Concat(previos.Where(m => m.Rol == RolPasajero).Reverse().Select(m => m.Contenido));
        DateOnly? diaPregunta = DiaNombrado(SinTildes(pregunta), hoy);
        foreach (var texto in textos)
        {
            var plano = SinTildes(texto);
            var ruta = ParadasNombradas(plano, paradas);
            if (ruta is null) continue;
            var fecha = diaPregunta ?? DiaNombrado(plano, hoy) ?? hoy;
            try
            {
                var encontrados = await itinerarios.BuscarAsync(ruta.Value.Origen.Id, ruta.Value.Destino.Id, fecha);
                return new ViajeDetectado(ruta.Value.Origen, ruta.Value.Destino, fecha, encontrados.Where(i => i.Salida > ahora).OrderBy(i => i.Salida).ToList());
            }
            catch (Exception error) when (error is ArgumentException or KeyNotFoundException) { return null; }
        }
        return null;
    }

    private static DateOnly? DiaNombrado(string plano, DateOnly hoy)
    {
        var sinFranja = plano.Replace("de la manana", " ", StringComparison.Ordinal);
        if (Regex.IsMatch(sinFranja, @"\bmanana\b")) return hoy.AddDays(1);
        if (Regex.IsMatch(sinFranja, @"\bhoy\b")) return hoy;
        return null;
    }

    // Paradas en el orden en que se nombran; gana el nombre más largo si dos se superponen («Colonia» / «Colonia Valdense»).
    private static (Parada Origen, Parada Destino)? ParadasNombradas(string plano, List<Parada> paradas)
    {
        var tomadas = new List<(int Inicio, int Fin, Parada Parada)>();
        foreach (var parada in paradas.OrderByDescending(p => p.Nombre.Length))
        {
            var nombre = SinTildes(parada.Nombre);
            if (nombre.Length < 3) continue;
            foreach (Match m in Regex.Matches(plano, $@"\b{Regex.Escape(nombre)}\b"))
                if (!tomadas.Any(t => m.Index < t.Fin && t.Inicio < m.Index + m.Length))
                    tomadas.Add((m.Index, m.Index + m.Length, parada));
        }
        var orden = tomadas.OrderBy(t => t.Inicio).Select(t => t.Parada).DistinctBy(p => p.Id).ToList();
        return orden.Count >= 2 ? (orden[0], orden[1]) : null;
    }

    private static string SinTildes(string texto)
    {
        var descompuesto = texto.ToLowerInvariant().Normalize(NormalizationForm.FormD);
        return new string(descompuesto.Where(c => CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark).ToArray());
    }

    private static void AgregarItinerarios(StringBuilder texto, ViajeDetectado viaje)
    {
        texto.AppendLine();
        texto.AppendLine(string.Create(CultureInfo.InvariantCulture,
            $"Itinerarios reales de {viaje.Origen.Nombre} a {viaje.Destino.Nombre} para {viaje.Fecha:yyyy-MM-dd} (los únicos válidos para ese viaje):"));
        if (viaje.Itinerarios.Count == 0) texto.AppendLine("No quedan itinerarios para ese día.");
        foreach (var i in viaje.Itinerarios.Take(30))
        {
            texto.Append(CultureInfo.InvariantCulture, $"{i.Salida:HH:mm}–{i.Llegada:HH:mm} ${Importe(i.PrecioTotal)} ");
            texto.Append(i.Transbordo is null ? "directo" : string.Create(CultureInfo.InvariantCulture,
                $"con transbordo en {i.Transbordo.Parada.Nombre} ({string.Join(" y ", i.Tramos.Select(t => $"{t.Salida:HH:mm}–{t.Llegada:HH:mm}"))})"));
            if (i.PrecioEstimado || i.SalidaEstimada || i.LlegadaEstimada) texto.Append(" (estimado)");
            texto.AppendLine();
        }
    }

    // Sin marcas del modelo: cada hora de salida real del viaje detectado que aparece en la respuesta genera su sugerencia.
    private static void AgregarPorHora(List<SugerenciaViajeDto> sugerencias, string texto, ViajeDetectado? viaje)
    {
        if (viaje is null) return;
        foreach (Match hora in HoraNombrada().Matches(texto))
        {
            if (sugerencias.Count >= MaximoSugerencias) return;
            var previo = texto[Math.Max(0, hora.Index - 30)..hora.Index];
            if (LlegadaPrevia().IsMatch(previo)) continue;
            var h = int.Parse(hora.Groups[1].Value, CultureInfo.InvariantCulture);
            var m = int.Parse(hora.Groups[2].Value, CultureInfo.InvariantCulture);
            var itinerario = viaje.Itinerarios.FirstOrDefault(i => i.Salida.Hour == h && i.Salida.Minute == m);
            if (itinerario is null || sugerencias.Any(s => s.Salida == itinerario.Salida && s.OrigenId == viaje.Origen.Id && s.DestinoId == viaje.Destino.Id)) continue;
            sugerencias.Add(Sugerencia(viaje.Origen, viaje.Destino, viaje.Fecha, itinerario));
        }
    }

    private static SugerenciaViajeDto Sugerencia(Parada origen, Parada destino, DateOnly fecha, ItinerarioDto itinerario) => new()
    {
        OrigenId = origen.Id, OrigenNombre = origen.Nombre, DestinoId = destino.Id, DestinoNombre = destino.Nombre,
        Fecha = fecha, Salida = itinerario.Salida, Llegada = itinerario.Llegada, PrecioTotal = itinerario.PrecioTotal,
        PrecioEstimado = itinerario.PrecioEstimado, ConTransbordo = itinerario.Transbordo is not null
    };
}
