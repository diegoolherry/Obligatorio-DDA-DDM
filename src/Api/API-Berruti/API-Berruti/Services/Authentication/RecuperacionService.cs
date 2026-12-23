using System.Security.Cryptography;
using System.Text;
using API_Berruti.DTOs.Authentication;
using API_Berruti.Repositories.Authentication;
using API_Berruti.Security.Authentication;
using API_Berruti.Services.Correos;

namespace API_Berruti.Services.Authentication;

public sealed class RecuperacionService(ICuentasRepository cuentas, IRecuperacionRepository recuperaciones,
    IEnvioRecuperacion envio, ParametrosCorreos correos, TimeProvider reloj) : IRecuperacionService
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
        if (await recuperaciones.GuardarAsync(usuario.Identificador, Hash(token), PoliticaSesion.AhoraUtc(reloj),
                Vigencia, IntervaloMinimo))
            await envio.EnviarAsync(usuario.Correo, correos.Restablecimiento(token));
    }

    public Task<bool> RestablecerAsync(SolicitudRestablecimientoDto solicitud) =>
        recuperaciones.RestablecerAsync(Hash(solicitud.Token), solicitud.ContrasenaNueva, PoliticaSesion.AhoraUtc(reloj));

    private static string Hash(string token) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(token)));
}
