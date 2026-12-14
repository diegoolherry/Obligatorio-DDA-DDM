namespace Web_App.Services.Administration;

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
