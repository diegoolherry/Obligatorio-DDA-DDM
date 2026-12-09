namespace API_Berruti.Repositories.Administration;

/// <summary>El cambio dejaría el sistema sin usuarios con rol Administrador (conflicto, 409).</summary>
public sealed class UltimoAdministradorException() : Exception("No se puede dejar el sistema sin administradores.");

/// <summary>El rol pedido no existe en la tabla de roles (conflicto, 409).</summary>
public sealed class RolNoDisponibleException() : Exception("El rol no está disponible.");

/// <summary>El actor del token ya no existe en la base: la identidad ya no es válida (401), no un objetivo inexistente (404).</summary>
public sealed class ActorAdministrativoInexistenteException() : Exception("El actor de la operación no existe.");
