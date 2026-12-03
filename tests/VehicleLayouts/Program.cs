using API_Berruti.Data.Catalogo;
using API_Berruti.Models.Operational;
using API_Berruti.Services.Vehiculos;

// FIN-002 / FIN-017 S4: academic 2+2 seat layouts, route-to-vehicle mapping and per-departure seat inventory.
// Run from the repository root: dotnet run --project tests/VehicleLayouts
var failures = new List<string>();
var checkCount = 0;
void Check(bool ok, string name) { checkCount++; if (!ok) failures.Add(name); }
bool Throws<T>(Action accion) where T : Exception { try { accion(); return false; } catch (T) { return true; } }
T? Capturar<T>(Action accion) where T : Exception { try { accion(); return null; } catch (T e) { return e; } }

try
{
    foreach (var total in new[] { 22, 28, 42, 46 })
    {
        var plano = PlanosAsientos.Construir(total);
        var filas = plano.GroupBy(a => a.Fila).OrderBy(grupo => grupo.Key).ToList();
        Check(plano.Count == total, $"{total}: cantidad de asientos");
        Check(plano.Select(a => a.Numero).Order().SequenceEqual(Enumerable.Range(1, total)), $"{total}: numeración 1..{total} sin repetir");
        Check(filas.Select(grupo => grupo.Key).SequenceEqual(Enumerable.Range(1, filas.Count)), $"{total}: filas consecutivas desde 1");
        Check(plano.All(a => a.Posicion is 1 or 2), $"{total}: dos posiciones por lado (2+2)");
        Check(filas.All(grupo => grupo.Count(a => a.Lado == LadoAsiento.Izquierdo) <= 2 && grupo.Count(a => a.Lado == LadoAsiento.Derecho) <= 2), $"{total}: nunca más de dos por lado");
        var completas = filas.Where(grupo => grupo.Count() == 4).ToList();
        Check(completas.All(grupo => grupo.Count(a => a.Lado == LadoAsiento.Izquierdo) == 2 && grupo.Count(a => a.Lado == LadoAsiento.Derecho) == 2), $"{total}: filas completas 2+2 con pasillo central");
        // Numbering per row: left window, left aisle, right aisle, right window.
        Check(completas.All(grupo => grupo.OrderBy(a => a.Numero).Select(a => (a.Lado, a.Posicion))
            .SequenceEqual([(LadoAsiento.Izquierdo, 1), (LadoAsiento.Izquierdo, 2), (LadoAsiento.Derecho, 2), (LadoAsiento.Derecho, 1)])), $"{total}: orden de numeración por fila");
        Check(filas.All(grupo => grupo.Min(a => a.Numero) == (grupo.Key - 1) * 4 + 1), $"{total}: cada fila empieza en 4(f-1)+1");

        var ultima = filas[^1].ToList();
        if (total == 28)
        {
            Check(filas.Count == 7 && filas.All(grupo => grupo.Count() == 4), "28: siete filas completas");
        }
        else
        {
            Check(ultima.Count == 2 && ultima.All(a => a.Lado == LadoAsiento.Izquierdo), $"{total}: termina en dos asientos izquierdos");
            Check(filas.Count == total / 4 + 1 && filas.Take(filas.Count - 1).All(grupo => grupo.Count() == 4), $"{total}: filas completas más la última de dos");
        }
    }

    foreach (var invalido in new[] { -1, 0, 1, 21, 23, 30, 40, 44, 47, 100 })
        Check(Throws<ConfiguracionAsientosException>(() => PlanosAsientos.Construir(invalido)), $"{invalido}: configuración desconocida falla sin plano inventado");
    Check(PlanosAsientos.Soportadas.SequenceEqual([22, 28, 42, 46]), "configuraciones soportadas 22/28/42/46");

    // Vehicles and their ids.
    var vehiculos = Vehiculo.Academicos;
    Check(vehiculos.Select(v => v.CantidadAsientos).Order().SequenceEqual([22, 28, 42, 46]), "un vehículo académico por configuración");
    Check(vehiculos.Select(v => v.Id).Distinct().Count() == 4 && vehiculos.All(v => v.Id == Vehiculo.IdPara(v.CantidadAsientos)), "ids de vehículo únicos y derivados de la configuración");
    Check(vehiculos.All(v => !string.IsNullOrWhiteSpace(v.Nombre)), "vehículos con nombre");

    // Route mapping: every catalog route must have a supported vehicle.
    var root = Directory.GetCurrentDirectory();
    var json = File.ReadAllText(Path.Combine(root, "src/Api/API-Berruti/API-Berruti/Data/Catalogo/horarios-invierno-2026.json"));
    var archivo = HorariosPublicados.Leer(json);
    var rutas = archivo.Bloques!.SelectMany(b => b.Rutas!).ToList();
    var mapa = VehiculosPorRuta.Asientos;
    foreach (var ruta in rutas)
        Check(mapa.TryGetValue(ruta.Clave, out var asientos) && PlanosAsientos.Soportadas.Contains(asientos), $"{ruta.Clave}: tiene vehículo asignado");
    Check(mapa.Keys.All(k => rutas.Any(r => r.Clave == k)), "el mapa no menciona rutas inexistentes");
    var esperado = new Dictionary<string, int>
    {
        ["NP-COL"] = 46, ["NP-COL-P"] = 46, ["COL-NP"] = 46, ["COL-NP-P"] = 46,
        ["CAR-MER"] = 42, ["MER-CAR"] = 42,
        ["OMB-RAD"] = 28, ["CON-RAD"] = 28, ["NP-CAR"] = 28, ["NP-CAR-P"] = 28, ["CAR-NP"] = 28, ["CAR-NP-P"] = 28,
        ["NP-AGR"] = 28, ["AGR-NP"] = 28
    };
    Check(esperado.Count == rutas.Count && esperado.All(p => mapa.GetValueOrDefault(p.Key) == p.Value), "mapa aprobado (S4): Palmira–Colonia 46, Carmelo–Mercedes 42, cortas 28");

    var sembrado = HorariosPublicados.Construir(archivo, []);
    Check(sembrado.Rutas.All(r => r.VehiculoId == Vehiculo.IdPara(mapa[r.Clave])), "las rutas sembradas apuntan a su vehículo");

    Check(VehiculosPorRuta.Validar(archivo).Count == 0, "el mapa no deja rutas sin vehículo ni configuraciones no soportadas");
    var sinRuta = new ArchivoHorarios { Bloques = [new BloqueArchivo { Clave = "B", Rutas = [new RutaArchivo { Clave = "NUEVA" }] }] };
    Check(VehiculosPorRuta.Validar(sinRuta).Any(e => e.Contains("NUEVA")), "una ruta sin vehículo asignado se detecta");
    Check(!json.Contains("\"vehiculo", StringComparison.OrdinalIgnoreCase), "la transcripción del horario no contiene campos de flota");
    Check(VehiculosPorRuta.AsientosDemoRadialColonia == 46, "demo Radial → Colonia usa 46 asientos");

    // Seat inventory per departure.
    var v46 = Vehiculo.Academicos.Single(v => v.CantidadAsientos == 46);
    var v28 = Vehiculo.Academicos.Single(v => v.CantidadAsientos == 28);
    var s1 = new Salida { Id = "SA-10", Fecha = new DateOnly(2026, 12, 1), VehiculoId = v46.Id };
    var s2 = new Salida { Id = "SA-11", Fecha = new DateOnly(2026, 12, 2), VehiculoId = v46.Id };
    var a1 = InventarioSalida.CrearAsientos(s1, v46);
    var a2 = InventarioSalida.CrearAsientos(s2, v46);
    Check(a1.Count == 46 && a1.All(a => a.SalidaId == "SA-10") && a1.Select(a => a.NumeroAsiento).Order().SequenceEqual(Enumerable.Range(1, 46)), "inventario de SA-10: 46 asientos numerados");
    Check(a2.All(a => a.SalidaId == "SA-11") && a2.Count == 46, "inventario de SA-11 pertenece a SA-11");
    Check(a1.Zip(a2).All(p => !ReferenceEquals(p.First, p.Second)) && !a1.Any(a => a2.Any(b => a.SalidaId == b.SalidaId && a.NumeroAsiento == b.NumeroAsiento)),
        "salidas del mismo vehículo tienen inventarios independientes");
    var s3 = new Salida { Id = "SA-12", Fecha = new DateOnly(2026, 12, 3), VehiculoId = v28.Id };
    Check(InventarioSalida.CrearAsientos(s3, v28).Count == 28, "otro vehículo determina otra cantidad de asientos");

    // Missing or incompatible configuration never yields a default plan.
    Check(Throws<ConfiguracionAsientosException>(() => InventarioSalida.CrearAsientos(new Salida { Id = "SA-13", Fecha = s1.Fecha }, null)), "salida sin vehículo: error explícito");
    Check(Throws<ConfiguracionAsientosException>(() => InventarioSalida.CrearAsientos(new Salida { Id = "SA-13", Fecha = s1.Fecha, VehiculoId = v46.Id }, null)), "vehículo ausente con salida asignada: error explícito");
    Check(Throws<ConfiguracionAsientosException>(() => InventarioSalida.CrearAsientos(new Salida { Id = "SA-13", Fecha = s1.Fecha }, v46)), "salida sin vehículo asignado frente a un vehículo: error explícito");
    Check(Throws<ConfiguracionAsientosException>(() => InventarioSalida.CrearAsientos(s3, v46)), "vehículo distinto del asignado: incompatible");
    Check(Throws<ConfiguracionAsientosException>(() => InventarioSalida.CrearAsientos(new Salida { Id = "SA-14", Fecha = s1.Fecha, VehiculoId = "VE-30" }, new Vehiculo { Id = "VE-30", Nombre = "x", CantidadAsientos = 30 })),
        "vehículo con configuración desconocida: error explícito");

    // Vehicle reassignment (S4): accepted only when every sold or held seat exists in the new plan.
    var v22 = vehiculos.Single(v => v.CantidadAsientos == 22);
    var de46 = Enumerable.Range(1, 46).ToList();
    var achica = ReasignacionVehiculo.Planificar("SA-20", de46, [3, 28], v28);
    Check(achica.Agregar.Count == 0 && achica.Quitar.SequenceEqual(Enumerable.Range(29, 18)), "46 → 28 con asientos 3 y 28 usados: quita 29..46");
    var agranda = ReasignacionVehiculo.Planificar("SA-20", Enumerable.Range(1, 28).ToList(), [1], v46);
    Check(agranda.Quitar.Count == 0 && agranda.Agregar.SequenceEqual(Enumerable.Range(29, 18)), "28 → 46: agrega 29..46 y conserva los números");
    var igual = ReasignacionVehiculo.Planificar("SA-20", de46, [46], v46);
    Check(igual.Agregar.Count == 0 && igual.Quitar.Count == 0, "mismo vehículo: no cambia el inventario");
    var sinPlano = ReasignacionVehiculo.Planificar("SA-20", [], [], v22);
    Check(sinPlano.Quitar.Count == 0 && sinPlano.Agregar.SequenceEqual(Enumerable.Range(1, 22)), "salida sin asientos: recibe el plano completo del vehículo");
    var rechazo = Capturar<VehiculoIncompatibleException>(() => ReasignacionVehiculo.Planificar("SA-20", de46, [5, 30, 23], v22));
    Check(rechazo is not null && rechazo.Message.Contains("SA-20") && rechazo.Message.Contains("23, 30") && !rechazo.Message.Contains(" 5"),
        "46 → 22 con asientos 23 y 30 usados: rechazo que nombra la salida y solo los asientos fuera del plano");
    Check(Throws<ConfiguracionAsientosException>(() => ReasignacionVehiculo.Planificar("SA-20", de46, [], new Vehiculo { Id = "VE-30", Nombre = "x", CantidadAsientos = 30 })),
        "reasignar a una configuración desconocida no inventa un plano");
}
catch (Exception e)
{
    failures.Add($"unexpected exception: {e}");
}

foreach (var failure in failures) Console.Error.WriteLine($"FAIL: {failure}");
Console.WriteLine($"{checkCount - failures.Count(f => !f.StartsWith("unexpected"))}/{checkCount} checks passed.");
return failures.Count == 0 ? 0 : 1;
