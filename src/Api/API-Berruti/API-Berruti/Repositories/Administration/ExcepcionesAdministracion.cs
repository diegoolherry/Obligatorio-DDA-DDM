namespace API_Berruti.Repositories.Administration;

/// <summary>El cambio dejaría el sistema sin usuarios con rol Administrador (conflicto, 409).</summary>
public sealed class UltimoAdministradorException() : Exception("No se puede dejar el sistema sin administradores.");

/// <summary>El rol pedido no existe en la tabla de roles (conflicto, 409).</summary>
public sealed class RolNoDisponibleException() : Exception("El rol no está disponible.");

/// <summary>El actor del token ya no existe en la base: la identidad ya no es válida (401), no un objetivo inexistente (404).</summary>
public sealed class ActorAdministrativoInexistenteException() : Exception("El actor de la operación no existe.");

/// <summary>
/// Otra operación cambió o bloqueó los mismos datos del catálogo (concurrencia, bloqueo vencido 1205, interbloqueo 1213 o
/// duplicado 1062): conflicto esperado (409). Un <c>DbUpdateException</c> cualquiera, como una falla al escribir la auditoría, no lo es.
/// </summary>
public sealed class CatalogoEscrituraConcurrenteException(Exception interna)
    : Exception("No se pudo guardar porque otra operación está usando el mismo dato.", interna);
