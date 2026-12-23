namespace API_Berruti.DTOs.Authentication
{
    // FIN-044: cuerpo constante del pedido de recuperación; no revela si la cuenta existe.
    public class RespuestaRecuperacionDto
    {
        public string Mensaje { get; set; } = "Si el correo corresponde a una cuenta, vas a recibir un enlace para restablecer la contraseña.";
    }
}
