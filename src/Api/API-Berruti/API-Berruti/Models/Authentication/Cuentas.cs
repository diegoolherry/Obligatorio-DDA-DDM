namespace API_Berruti.Models.Authentication;

// Entidades internas; nunca son respuestas HTTP ni credenciales reales.
public class Usuario
{
    public string Identificador { get; set; } = string.Empty;
    public string IdentificadorPublico { get; set; } = string.Empty;
    // FIN-023: nombre visible del pasajero; las cuentas anteriores a la migración quedan con ''.
    public string Nombre { get; set; } = string.Empty;
    public string Correo { get; set; } = string.Empty;
    // Hash con sal (IPasswordHasher<Usuario>), nunca la contraseña legible. Se conserva el nombre de columna.
    public string Contrasena { get; set; } = string.Empty;
    public bool Activo { get; set; } = true;
    // FIN-044: se incrementa al restablecer la contraseña; los JWT con otra versión dejan de valer.
    public int VersionCredencial { get; set; }
}

// FIN-044: a lo sumo una recuperación por usuario; pedir otra la reemplaza. Solo se guarda el hash del token.
public class RecuperacionContrasena
{
    public string UsuarioId { get; set; } = string.Empty;
    public string TokenHash { get; set; } = string.Empty;
    public DateTime CreadoUtc { get; set; }
    public DateTime VenceUtc { get; set; }
    public DateTime? UsadoUtc { get; set; }
}

public class Rol
{
    public string Identificador { get; set; } = string.Empty;
    public string Nombre { get; set; } = string.Empty;
}

public class UsuarioRol
{
    public string UsuarioId { get; set; } = string.Empty;
    public string RolId { get; set; } = string.Empty;
}

public class ContadorEntidad
{
    public string Prefijo { get; set; } = string.Empty;
    public int Ultimo { get; set; }
}
