using System.Security.Cryptography;
using API_Berruti.DTOs.Authentication;

namespace API_Berruti.Security.Authentication;

public static class PoliticaSesion
{
    // Valor aleatorio de 32 bytes en Base64url: identificador público del usuario (claim `sub`), no un secreto.
    public static string NuevoToken() => Convert.ToBase64String(RandomNumberGenerator.GetBytes(32))
        .TrimEnd('=').Replace('+', '-').Replace('/', '_');

    // DATETIME(6) stores microseconds, not .NET's 100 ns ticks. Truncate before persisting/returning.
    public static DateTime AhoraUtc(TimeProvider reloj)
    {
        var ahora = reloj.GetUtcNow().UtcDateTime;
        return new DateTime(ahora.Ticks - ahora.Ticks % 10, DateTimeKind.Utc);
    }

    // Un usuario tiene exactamente un rol: cero, varios o un nombre inválido fallan cerrado.
    public static RolIngreso Rol(IEnumerable<string> nombres)
    {
        var lista = nombres.ToArray();
        if (lista.Length != 1) throw new InvalidOperationException("Se requiere exactamente un rol de servidor.");
        if (!Enum.TryParse<RolIngreso>(lista[0], out var rol) || !Enum.IsDefined(rol) || rol.ToString() != lista[0])
            throw new InvalidOperationException("Rol de servidor inválido.");
        return rol;
    }
}
