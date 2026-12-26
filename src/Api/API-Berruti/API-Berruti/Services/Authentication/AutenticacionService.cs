using System.Globalization;
using API_Berruti.DTOs.Authentication;
using API_Berruti.Models.Authentication;
using API_Berruti.Repositories.Authentication;
using API_Berruti.Security.Authentication;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace API_Berruti.Services.Authentication;

public class AutenticacionService : IAutenticacionService
{
    private readonly ICuentasRepository _cuentas;
    private readonly IPasswordHasher<Usuario> _hasher;
    private readonly EmisorJwt _emisor;
    private readonly TimeProvider _reloj;

    public AutenticacionService(ICuentasRepository cuentas, IPasswordHasher<Usuario> hasher,
        EmisorJwt emisor, TimeProvider reloj)
    {
        _cuentas = cuentas;
        _hasher = hasher;
        _emisor = emisor;
        _reloj = reloj;
    }

    public async Task<RespuestaIngresoDto?> IngresarAsync(SolicitudIngresoDto solicitud)
    {
        var usuario = await _cuentas.BuscarPorCorreoAsync(solicitud.Correo);
        // Correo exacto (sin recortar ni normalizar mayúsculas). Usuario inexistente, inactivo o con
        // contraseña incorrecta producen el mismo rechazo. SuccessRehashNeeded también es éxito.
        if (usuario == null || !usuario.Activo || usuario.Correo != solicitud.Correo ||
            !ContrasenaValida(usuario, solicitud.Contrasena))
            return null;
        if (string.IsNullOrWhiteSpace(usuario.IdentificadorPublico)) throw new InvalidOperationException();
        // El rol sale de la base de datos del servidor, nunca de la solicitud.
        var rol = PoliticaSesion.Rol(await _cuentas.ConsultarRolesAsync(usuario.Identificador));
        // La versión sale de la misma lectura que la contraseña verificada: un restablecimiento simultáneo no la alcanza.
        var (token, vence) = _emisor.Emitir(usuario.IdentificadorPublico, rol, PoliticaSesion.AhoraUtc(_reloj),
            usuario.VersionCredencial);
        return new RespuestaIngresoDto { IdentificadorUsuario = usuario.IdentificadorPublico, Rol = rol,
            Token = token, VenceEnUtc = vence.ToString("yyyy-MM-dd'T'HH:mm:ss.ffffff'Z'", CultureInfo.InvariantCulture) };
    }

    public async Task<RespuestaRegistroDto?> RegistrarAsync(SolicitudRegistroDto solicitud)
    {
        // Correo exacto, igual que el ingreso: la cuenta se usa después con el mismo texto.
        if (await _cuentas.BuscarPorCorreoAsync(solicitud.Correo) != null) return null;
        // El rol es siempre Pasajero y sale de la base; la solicitud no tiene rol. Sin ese rol sembrado, falla cerrado.
        var rol = await _cuentas.BuscarRolAsync(RolIngreso.Pasajero)
            ?? throw new InvalidOperationException("Falta el rol Pasajero en la base.");
        try
        {
            // El repositorio guarda solo el hash con sal (IPasswordHasher<Usuario>).
            await _cuentas.CrearUsuarioAsync(solicitud.Nombre.Trim(), solicitud.Correo, solicitud.Contrasena, rol.Identificador);
        }
        catch (DbUpdateException)
        {
            // Otra alta simultánea con el mismo correo ganó el índice único uq_usuario_correo.
            if (await _cuentas.BuscarPorCorreoAsync(solicitud.Correo) != null) return null;
            throw;
        }
        return new RespuestaRegistroDto { Correo = solicitud.Correo, Rol = RolIngreso.Pasajero };
    }

    private bool ContrasenaValida(Usuario usuario, string contrasena)
    {
        try { return _hasher.VerifyHashedPassword(usuario, usuario.Contrasena, contrasena) != PasswordVerificationResult.Failed; }
        // Un valor guardado que no es un hash (p. ej. una contraseña legible anterior) no autentica nunca.
        catch (FormatException) { return false; }
    }
}
