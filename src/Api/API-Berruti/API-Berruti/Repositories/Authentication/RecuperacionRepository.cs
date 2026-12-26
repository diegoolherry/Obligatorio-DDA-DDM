using System.Data;
using API_Berruti.Data;
using API_Berruti.Models.Authentication;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace API_Berruti.Repositories.Authentication;

// FIN-044. Las dos escrituras bloquean primero la fila del usuario, que siempre existe: así se serializan también los primeros
// pedidos (todavía sin fila de recuperación) sin gap locks. ReadCommitted hace que las lecturas posteriores al bloqueo vean
// lo último confirmado.
public sealed class RecuperacionRepository(BerrutiDbContext contexto, IPasswordHasher<Usuario> hasher) : IRecuperacionRepository
{
    public async Task<bool> GuardarAsync(string usuarioId, string tokenHash, DateTime ahoraUtc, TimeSpan vigencia, TimeSpan intervalo)
    {
        await using var transaccion = await contexto.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        await BloquearUsuarioAsync(usuarioId);
        var fila = await contexto.RecuperacionesContrasena.SingleOrDefaultAsync(r => r.UsuarioId == usuarioId);
        if (fila != null && ahoraUtc - fila.CreadoUtc < intervalo) return false;
        if (fila == null)
        {
            fila = new RecuperacionContrasena { UsuarioId = usuarioId };
            contexto.RecuperacionesContrasena.Add(fila);
        }
        fila.TokenHash = tokenHash;
        fila.CreadoUtc = ahoraUtc;
        fila.VenceUtc = ahoraUtc + vigencia;
        fila.UsadoUtc = null;
        await contexto.SaveChangesAsync();
        await transaccion.CommitAsync();
        return true;
    }

    public async Task<bool> RestablecerAsync(string tokenHash, string contrasenaNueva, DateTime ahoraUtc)
    {
        var usuarioId = await contexto.RecuperacionesContrasena.AsNoTracking().Where(r => r.TokenHash == tokenHash)
            .Select(r => r.UsuarioId).SingleOrDefaultAsync();
        if (usuarioId == null) return false;
        // El hash con sal se calcula antes de bloquear para no retener la fila durante ese trabajo.
        var contrasena = hasher.HashPassword(new Usuario { Identificador = usuarioId }, contrasenaNueva);

        await using var transaccion = await contexto.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        await BloquearUsuarioAsync(usuarioId);
        var fila = await contexto.RecuperacionesContrasena
            .SingleOrDefaultAsync(r => r.UsuarioId == usuarioId && r.TokenHash == tokenHash);
        if (fila == null || fila.UsadoUtc != null || ahoraUtc >= fila.VenceUtc) return false;
        var usuario = await contexto.Usuarios.SingleAsync(u => u.Identificador == usuarioId);
        if (!usuario.Activo) return false;
        // Contraseña, versión de credencial y consumo del token se confirman juntos o ninguno.
        usuario.Contrasena = contrasena;
        usuario.VersionCredencial++;
        fila.UsadoUtc = ahoraUtc;
        await contexto.SaveChangesAsync();
        await transaccion.CommitAsync();
        return true;
    }

    private Task BloquearUsuarioAsync(string usuarioId) => contexto.Database.ExecuteSqlInterpolatedAsync(
        $"SELECT usuario_id FROM usuario WHERE usuario_id = {usuarioId} FOR UPDATE");
}
