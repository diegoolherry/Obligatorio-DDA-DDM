using MySql.Data.MySqlClient;
using Microsoft.EntityFrameworkCore;

namespace API_Berruti.Repositories.Administration;

public sealed class AsignacionRolConcurrenteException(Exception interna)
    : InvalidOperationException("La asignación cambió durante otra operación. Recargá y volvé a intentar.", interna)
{
    public static bool EsConflictoEsperado(Exception error)
    {
        for (var actual = error; actual is not null; actual = actual.InnerException)
        {
            if (actual is DbUpdateConcurrencyException) return true;
            if (actual is MySqlException duplicado
                && EsDuplicadoMembresia(duplicado.Number, duplicado.Message))
                return true;
        }
        return false;
    }

    public static bool EsDuplicadoMembresia(int codigo, string mensaje) =>
        codigo == 1062 && (mensaje.Contains("ux_usuario_rol_usuario_id", StringComparison.OrdinalIgnoreCase)
            || mensaje.Contains("usuario_rol.PRIMARY", StringComparison.OrdinalIgnoreCase));
}

public interface IUsuariosAdministracionRepository
{
    Task<IReadOnlyList<(string IdentificadorPublico, string Correo, string? Rol)>> ListarAsync(CancellationToken cancellationToken);
    Task<AsignacionRolRegistro> AsignarRolAsync(string identificadorPublico, string rol, string actorIdentificadorPublico, DateTime ahoraUtc, CancellationToken cancellationToken);
}

public sealed record AsignacionRolRegistro(string IdentificadorPublico, string Correo, string Rol, bool CambioRealizado);
