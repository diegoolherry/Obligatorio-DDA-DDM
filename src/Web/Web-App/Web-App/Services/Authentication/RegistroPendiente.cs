namespace Web_App.Services.Authentication;

// Estado scoped por circuito: lleva el correo recién registrado hasta el ingreso sin ponerlo en la URL.
// No guarda contraseñas ni tokens y se consume una sola vez.
public class RegistroPendiente
{
    private string? _correo;

    public void Publicar(string correo) => _correo = correo;

    public string? Consumir()
    {
        var correo = _correo;
        _correo = null;
        return correo;
    }
}
