using Web_App.Components.Ui;

// FIN-021: cálculos del mapa de la Web que no dependen de Leaflet ni del navegador.
// El comportamiento con Leaflet (clic, centrado) se verifica con el recorrido manual del PR.
var fallas = new List<string>();
var total = 0;
void Check(bool ok, string nombre) { total++; if (!ok) fallas.Add(nombre); }

// Rango válido: latitud -90..90 y longitud -180..180, bordes incluidos.
Check(CoordenadasMapa.EnRango(-34.4626m, -57.84m), "Colonia está en rango");
Check(CoordenadasMapa.EnRango(-90m, 180m) && CoordenadasMapa.EnRango(90m, -180m), "los bordes están en rango");
Check(!CoordenadasMapa.EnRango(95m, -57m), "latitud 95 está fuera de rango");
Check(!CoordenadasMapa.EnRango(-34m, -181m), "longitud -181 está fuera de rango");

// Un clic en otra copia del mundo da longitudes fuera de ±180: se llevan a [-180, 180).
// double no es exacto (-57.84 vuelve como -57.840000000000003); DesdeClic lo absorbe al redondear a 6 decimales.
Check(Math.Abs(CoordenadasMapa.NormalizarLongitud(-57.84) - -57.84) < 1e-9, "una longitud normal no cambia");
Check(CoordenadasMapa.NormalizarLongitud(190) == -170, "190 pasa a -170");
Check(CoordenadasMapa.NormalizarLongitud(-190) == 170, "-190 pasa a 170");
Check(CoordenadasMapa.NormalizarLongitud(540) == -180, "540 pasa a -180");
Check(CoordenadasMapa.NormalizarLongitud(180) == -180, "180 pasa a -180 (mismo meridiano)");

// La coordenada de un clic llega con 6 decimales, lo mismo que acepta la API.
var clic = CoordenadasMapa.DesdeClic(-34.46261234567, -57.84009876543);
Check(clic == (-34.462612m, -57.840099m), "el clic se redondea a 6 decimales");
var clicOtraCopia = CoordenadasMapa.DesdeClic(-34.5, 302.16);
Check(clicOtraCopia == (-34.5m, -57.84m), "el clic en otra copia del mundo cae en la longitud equivalente");

Console.WriteLine(fallas.Count == 0 ? $"{total}/{total} Web map checks passed." : $"FAIL: {string.Join("; ", fallas)}");
return fallas.Count == 0 ? 0 : 1;
