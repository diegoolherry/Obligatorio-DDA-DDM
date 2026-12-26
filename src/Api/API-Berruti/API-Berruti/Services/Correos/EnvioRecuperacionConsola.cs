namespace API_Berruti.Services.Correos;

// Envío simulado: el enlace aparece en la consola de la API y solo en Development.
public sealed class EnvioRecuperacionConsola(IHostEnvironment entorno) : IEnvioRecuperacion
{
    public Task EnviarAsync(string destinatario, Uri enlace)
    {
        if (entorno.IsDevelopment())
            Console.WriteLine("Recuperación de contraseña (solo desarrollo): " + enlace.AbsoluteUri);
        return Task.CompletedTask;
    }
}
