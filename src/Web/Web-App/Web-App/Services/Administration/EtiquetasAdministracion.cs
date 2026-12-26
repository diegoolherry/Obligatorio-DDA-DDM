namespace Web_App.Services.Administration;

public static class EtiquetasAdministracion
{
    // Quitarle el rol Vendedor a una cuenta vinculada borra el vínculo: se avisa antes de confirmar.
    public static string ConfirmacionRol(string rol, string correo, string? agenciaQueSePierde) =>
        $"¿Asignar el rol {rol} a {correo}? La cuenta va a tener que volver a ingresar."
        + (agenciaQueSePierde is null ? "" : $" Además se va a quitar el vínculo con la agencia «{agenciaQueSePierde}»; para recuperarlo hay que volver a vincularla.");

    public static string MensajeEliminado(string recurso) => recurso switch
    {
        "parada" => "Parada eliminada.",
        "tarifa" => "Tarifa eliminada.",
        "tramo" => "Tramo eliminado.",
        "servicio" => "Servicio eliminado.",
        _ => "Elemento eliminado."
    };
}
