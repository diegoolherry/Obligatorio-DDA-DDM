namespace Web_App.Models.Authentication;

// No credenciales ni identificadores en el estado que consume la vista.
// Cada usuario tiene un único rol; null sin sesión.
public record EstadoSesion(bool Autenticada, bool Ocupada, RolIngreso? Rol)
{
    // Solo para mostrar u ocultar enlaces: la API comprueba cada permiso con el token.
    public bool EsPasajero => Autenticada && Rol == RolIngreso.Pasajero;
    public bool EsAdministrador => Autenticada && Rol == RolIngreso.Administrador;
    public bool EsVendedor => Autenticada && Rol == RolIngreso.Vendedor;
}

public record ResultadoAutenticacion(bool Exito, int? EstadoHttp, string Codigo, string Mensaje);
