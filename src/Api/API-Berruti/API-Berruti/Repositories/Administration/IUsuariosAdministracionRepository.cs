using MySql.Data.MySqlClient;
using Microsoft.EntityFrameworkCore;

namespace API_Berruti.Repositories.Administration;

// Otra operación cambió o bloqueó los mismos datos (duplicado de membresía, bloqueo vencido 1205 o interbloqueo 1213).
// Hereda de Exception, no de InvalidOperationException: así un SingleOrDefault u otra InvalidOperationException interna
// no se confunde con este conflicto esperado. El controller la traduce a 409 con un mensaje seguro.
public sealed class AsignacionRolConcurrenteException(Exception interna)
    : Exception("La asignación cambió durante otra operación. Recargá y volvé a intentar.", interna)
{
    private const int EsperaDeBloqueoVencida = 1205;
    private const int Interbloqueo = 1213;

    // Recorre la cadena de excepciones internas: EF envuelve el MySqlException en DbUpdateException al guardar, pero las
    // consultas FOR UPDATE (FromSql) lo lanzan directamente.
    public static bool EsConflictoEsperado(Exception error)
    {
        for (var actual = error; actual is not null; actual = actual.InnerException)
        {
            if (actual is DbUpdateConcurrencyException) return true;
            if (actual is MySqlException mysql
                && (EsBloqueoOInterbloqueo(mysql.Number) || EsDuplicadoMembresia(mysql.Number, mysql.Message)))
                return true;
        }
        return false;
    }

    public static bool EsBloqueoOInterbloqueo(int codigo) => codigo is EsperaDeBloqueoVencida or Interbloqueo;

    // MySQL informa el 1062 sin un campo con el nombre de la restricción: solo lo trae el texto del mensaje
    // («... for key 'usuario_rol.ux_usuario_rol_usuario_id'» o «'usuario_rol.PRIMARY'»). Es frágil ante un cambio de
    // formato del servidor, pero acota el conflicto a esta tabla: un duplicado de otra restricción sigue siendo un error real.
    public static bool EsDuplicadoMembresia(int codigo, string mensaje) =>
        codigo == 1062 && (mensaje.Contains("ux_usuario_rol_usuario_id", StringComparison.OrdinalIgnoreCase)
            || mensaje.Contains("usuario_rol.PRIMARY", StringComparison.OrdinalIgnoreCase));
}

public interface IUsuariosAdministracionRepository
{
    Task<IReadOnlyList<(string IdentificadorPublico, string Correo, string? Rol, string? AgenciaId)>> ListarAsync(CancellationToken cancellationToken);
    Task<AsignacionRolRegistro> AsignarRolAsync(string identificadorPublico, string rol, string actorIdentificadorPublico, DateTime ahoraUtc, CancellationToken cancellationToken);
}

public sealed record AsignacionRolRegistro(string IdentificadorPublico, string Correo, string Rol, bool CambioRealizado, string? AgenciaId = null);
