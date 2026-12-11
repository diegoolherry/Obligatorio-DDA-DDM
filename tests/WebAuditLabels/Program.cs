using Web_App.Services.Administration;

var count = 0;
var failures = new List<string>();
void Equal(string expected, string actual, string name)
{
    count++;
    if (expected != actual) failures.Add($"{name}: expected '{expected}', got '{actual}'");
}

// S1: el mensaje de baja concuerda en género con el recurso.
Equal("Parada eliminada.", EtiquetasAdministracion.MensajeEliminado("parada"), "mensaje parada");
Equal("Tramo eliminado.", EtiquetasAdministracion.MensajeEliminado("tramo"), "mensaje tramo");
Equal("Servicio eliminado.", EtiquetasAdministracion.MensajeEliminado("servicio"), "mensaje servicio");
Equal("Tarifa eliminada.", EtiquetasAdministracion.MensajeEliminado("tarifa"), "mensaje tarifa");
Equal("Elemento eliminado.", EtiquetasAdministracion.MensajeEliminado("otro"), "mensaje desconocido");

// S2: etiqueta legible para cada Accion/Recurso emitido por la API.
foreach (var (accion, esperado) in new[] {
    ("crear", "Crear"), ("actualizar", "Actualizar"), ("eliminar", "Eliminar"), ("asignar_rol", "Asignar rol"),
    ("asignar_abonos", "Asignar abonos"), ("renovar_abonos", "Renovar abonos"),
    ("suspender_abonos", "Suspender abonos"), ("reactivar_abonos", "Reactivar abonos") })
    Equal(esperado, EtiquetasAuditoria.Accion(accion), $"accion {accion}");
foreach (var (recurso, esperado) in new[] {
    ("parada", "parada"), ("tramo", "tramo"), ("servicio", "servicio"), ("tarifa", "tarifa"),
    ("feriado", "feriado"), ("excepcion", "excepción de calendario"), ("salida", "salida"),
    ("usuario", "usuario"), ("asignacion_abonos", "asignación de abonos") })
    Equal(esperado, EtiquetasAuditoria.Recurso(recurso), $"recurso {recurso}");
Equal("Crear tramo", EtiquetasAuditoria.Evento("crear", "tramo"), "evento crear tramo");
Equal("Eliminar feriado", EtiquetasAuditoria.Evento("eliminar", "feriado"), "evento eliminar feriado");
Equal("Asignar rol", EtiquetasAuditoria.Evento("asignar_rol", "usuario"), "evento asignar rol");
Equal("Reactivar abonos", EtiquetasAuditoria.Evento("reactivar_abonos", "asignacion_abonos"), "evento reactivar abonos");
Equal("Actualizar salida", EtiquetasAuditoria.Evento("actualizar", "salida"), "evento actualizar salida");
Equal("Crear excepción de calendario", EtiquetasAuditoria.Evento("crear", "excepcion"), "evento crear excepcion");

// Valores desconocidos o vacíos: texto de respaldo sin excepción.
Equal("Acción desconocida (algo_raro)", EtiquetasAuditoria.Accion("algo_raro"), "accion desconocida");
Equal("Recurso desconocido (cosa_rara)", EtiquetasAuditoria.Recurso("cosa_rara"), "recurso desconocido");
Equal("Acción desconocida", EtiquetasAuditoria.Accion(null), "accion nula");
Equal("Recurso desconocido", EtiquetasAuditoria.Recurso(" "), "recurso vacio");
Equal("Acción desconocida (x) · recurso desconocido (y)", EtiquetasAuditoria.Evento("x", "y"), "evento desconocido");

if (failures.Count > 0) { failures.ForEach(Console.Error.WriteLine); return 1; }
Console.WriteLine($"{count}/{count} Web audit label checks passed.");
return 0;
