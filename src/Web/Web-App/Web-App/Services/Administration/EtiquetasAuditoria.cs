namespace Web_App.Services.Administration;

/// <summary>Textos legibles de la auditoría y de las bajas; un único lugar para los valores emitidos por la API.</summary>
public static class EtiquetasAuditoria
{
    private static readonly Dictionary<string, string> Acciones = new()
    {
        ["crear"] = "Crear",
        ["actualizar"] = "Actualizar",
        ["eliminar"] = "Eliminar",
        ["asignar_rol"] = "Asignar rol",
        ["asignar_abonos"] = "Asignar abonos",
        ["renovar_abonos"] = "Renovar abonos",
        ["suspender_abonos"] = "Suspender abonos",
        ["reactivar_abonos"] = "Reactivar abonos"
    };

    private static readonly Dictionary<string, string> Recursos = new()
    {
        ["parada"] = "parada",
        ["tramo"] = "tramo",
        ["servicio"] = "servicio",
        ["tarifa"] = "tarifa",
        ["feriado"] = "feriado",
        ["excepcion"] = "excepción de calendario",
        ["salida"] = "salida",
        ["usuario"] = "usuario",
        ["asignacion_abonos"] = "asignación de abonos"
    };

    // Acciones cuyo texto ya nombra el recurso: no se les agrega el sufijo.
    private static readonly HashSet<string> AccionesAutocontenidas =
        ["asignar_rol", "asignar_abonos", "renovar_abonos", "suspender_abonos", "reactivar_abonos"];

    public static string Accion(string? accion) =>
        accion is not null && Acciones.TryGetValue(accion, out var texto) ? texto
        : string.IsNullOrWhiteSpace(accion) ? "Acción desconocida" : $"Acción desconocida ({accion})";

    public static string Recurso(string? recurso) =>
        recurso is not null && Recursos.TryGetValue(recurso, out var texto) ? texto
        : string.IsNullOrWhiteSpace(recurso) ? "Recurso desconocido" : $"Recurso desconocido ({recurso})";

    public static string Evento(string? accion, string? recurso)
    {
        var accionConocida = accion is not null && Acciones.ContainsKey(accion);
        var recursoConocido = recurso is not null && Recursos.ContainsKey(recurso);
        if (accionConocida && accion is not null && AccionesAutocontenidas.Contains(accion)) return Acciones[accion];
        if (accionConocida && recursoConocido) return $"{Acciones[accion!]} {Recursos[recurso!]}";
        return $"{Accion(accion)} · {char.ToLowerInvariant(Recurso(recurso)[0])}{Recurso(recurso)[1..]}";
    }
}

public static class EtiquetasAdministracion
{
    public static string MensajeEliminado(string recurso) => recurso switch
    {
        "parada" => "Parada eliminada.",
        "tarifa" => "Tarifa eliminada.",
        "tramo" => "Tramo eliminado.",
        "servicio" => "Servicio eliminado.",
        _ => "Elemento eliminado."
    };
}
