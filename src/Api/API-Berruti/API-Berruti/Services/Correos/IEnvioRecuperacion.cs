namespace API_Berruti.Services.Correos;

// FIN-044: entrega del enlace de recuperación. Un proveedor real reemplaza esta interfaz; el enlace no se guarda.
public interface IEnvioRecuperacion
{
    Task EnviarAsync(string destinatario, Uri enlace);
}
