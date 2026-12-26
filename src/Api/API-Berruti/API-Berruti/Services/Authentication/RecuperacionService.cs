using System.Security.Cryptography;
using System.Text;
using API_Berruti.DTOs.Authentication;
using API_Berruti.Repositories.Authentication;
using API_Berruti.Security.Authentication;
using API_Berruti.Services.Correos;

namespace API_Berruti.Services.Authentication;

public sealed class RecuperacionService(ICuentasRepository cuentas, IRecuperacionRepository recuperaciones,
    IEnvioRecuperacion envio, ParametrosCorreos correos, TimeProvider reloj, ILogger<RecuperacionService> registro)
    : IRecuperacionService
{
    public static readonly TimeSpan Vigencia = TimeSpan.FromMinutes(30);
    public static readonly TimeSpan IntervaloMinimo = TimeSpan.FromMinutes(1);

    public async Task SolicitarAsync(SolicitudRecuperacionDto solicitud)
    {
        // 32 bytes aleatorios en Base64url. No se hace trabajo costoso distinto según exista la cuenta.
        var token = PoliticaSesion.NuevoToken();
        var usuario = await cuentas.BuscarPorCorreoAsync(solicitud.Correo);
        // Correo exacto, igual que el ingreso.
        if (usuario == null || !usuario.Activo || usuario.Correo != solicitud.Correo) return;
        // Guardar y entregar solo ocurren con una cuenta: si fallan, la respuesta no puede cambiar. La búsqueda queda fuera,
        // así una base caída falla igual para cualquier correo.
        try
        {
            if (await recuperaciones.GuardarAsync(usuario.Identificador, Hash(token), PoliticaSesion.AhoraUtc(reloj),
                    Vigencia, IntervaloMinimo))
                await envio.EnviarAsync(usuario.Correo, correos.Restablecimiento(token));
        }
        catch (Exception error)
        {
            // Solo el tipo: el mensaje puede traer el correo, el token o el enlace.
            registro.LogError("No se pudo emitir el enlace de recuperación ({Tipo}).", error.GetType().Name);
        }
    }

    public Task<bool> RestablecerAsync(SolicitudRestablecimientoDto solicitud) =>
        recuperaciones.RestablecerAsync(Hash(solicitud.Token), solicitud.ContrasenaNueva, PoliticaSesion.AhoraUtc(reloj));

    private static string Hash(string token) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(token)));
}
