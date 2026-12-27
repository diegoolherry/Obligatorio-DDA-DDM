namespace API_Berruti.Models.Operational;

// FIN-002: vehículo con una configuración académica de asientos (plano 2+2; ver PlanosAsientos).
// No representa la flota real de la empresa: son configuraciones de referencia del proyecto.
public class Vehiculo
{
    public string Id { get; set; } = string.Empty;
    public string Nombre { get; set; } = string.Empty;
    public int CantidadAsientos { get; set; }
    // FIN-048: lugares parados que admite cada salida con este modelo, por segmento entre paradas. 0 = no se venden.
    public int MaximoParados { get; set; }

    // Tope técnico del máximo (ck_vehiculo_maximo_parados).
    public const int MaximoParadosPermitido = 50;

    // Cantidades de asientos con plano académico definido (ver PlanosAsientos).
    public static IReadOnlyList<int> ConfiguracionesSoportadas { get; } = [22, 28, 42, 46];

    // Identificador estable de cada vehículo académico, derivado de su configuración (VE-46).
    public static string IdPara(int cantidadAsientos) => $"VE-{cantidadAsientos}";

    // Un vehículo por configuración soportada; se siembra con la migración FIN-002.
    public static IReadOnlyList<Vehiculo> Academicos { get; } = ConfiguracionesSoportadas
        .Select(n => new Vehiculo { Id = IdPara(n), Nombre = $"Vehículo académico de {n} asientos", CantidadAsientos = n })
        .ToList();
}
