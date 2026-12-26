---
title: Cuentas y acceso — visión general
owner: TBD
sources:
  - src/Api/API-Berruti/API-Berruti/Controllers/AuthenticationController.cs
  - src/Api/API-Berruti/API-Berruti/Controllers/Administration/UsuariosController.cs
  - src/Api/API-Berruti/API-Berruti/Security/Authentication/**
  - src/Api/API-Berruti/API-Berruti/Services/Authentication/**
  - src/Api/API-Berruti/API-Berruti/Services/Administration/**
  - src/Api/API-Berruti/API-Berruti/Services/Identifiers/**
  - src/Api/API-Berruti/API-Berruti/Repositories/Authentication/**
  - src/Api/API-Berruti/API-Berruti/Repositories/Administration/**
  - src/Web/Web-App/Web-App/Services/Authentication/**
  - src/Web/Web-App/Web-App/Components/Pages/Login.razor
  - src/Web/Web-App/Web-App/Components/Pages/Registro.razor
  - src/Web/Web-App/Web-App/Components/Pages/Admin/AdministracionUsuarios.razor
  - src/Web/Web-App/Web-App/Components/Pages/Admin/AdministracionAgencias.razor
  - src/Web/Web-App/Web-App/Components/Pages/Vendedor/Mostrador.razor
  - src/Web/Web-App/Web-App/Services/Administration/**
  - src/Web/Web-App/Web-App/Services/Operational/MostradorCliente.cs
  - src/Mobile/src/components/Authentication/**
  - src/Mobile/src/services/Authentication/**
  - src/Mobile/src/navigation/visibleTabs.ts
verified: 6422ca7
status: current
---

# Cuentas y acceso

Alta pública de pasajeros, ingreso con JWT, cierre de sesión en el cliente, directorio de usuarios con asignación de rol, agencias y vendedores y auditoría de las escrituras administrativas.

| Quién | Qué hace | Dónde |
|---|---|---|
| Visitante | Crea una cuenta de pasajero e ingresa | Web `/registro` y `/ingreso`, Mobile pestaña `ingreso` |
| Pasajero, cobrador, administrador | Ingresa y sale | Web y Mobile |
| Vendedor | Ingresa, sale y consulta su agencia | Web `/mostrador` (Mobile no admite el rol) |
| Administrador | Lista usuarios, asigna un rol y vincula o reemplaza la agencia de un vendedor | Web `/admin/usuarios` |
| Administrador | Crea y renombra agencias | Web `/admin/agencias` |

El mecanismo del token y sus decisiones están en [contratos de autenticación](../../../reference/auth-contracts.md) y en los ADR [0005](../../adr/0005-jwt-sin-estado.md) y [0008](../../adr/0008-rol-unico-por-usuario.md). Qué rol puede llamar cada ruta está en [roles y permisos](../../../reference/roles-permissions.md).

## Componentes (C4 nivel 3)

```mermaid
flowchart TB
    subgraph clientes["Clientes"]
        web["Web: SesionCliente, RegistroCliente, UsuariosAdministracionCliente, AgenciasAdministracionCliente, MostradorCliente"]
        movil["Mobile: AuthenticationService"]
    end
    subgraph api["API"]
        lim["LimiteAutenticacion"]
        authc["AuthenticationController"]
        usrc["UsuariosController"]
        auths["AutenticacionService"]
        usrs["UsuariosAdministracionService"]
        jwt["EmisorJwt"]
        cuentas["CuentasRepository"]
        cont["ContadoresRepository"]
        usrr["UsuariosAdministracionRepository"]
        audit["AuditoriaCatalogoExtensions"]
    end
    db[("MySQL")]
    web --> lim
    movil --> lim
    lim --> authc --> auths --> cuentas --> cont
    auths --> jwt
    lim --> usrc --> usrs --> usrr
    cuentas --> db
    cont --> db
    usrr --> db
    audit --> db
```

| Componente | Responsabilidad | Código (bajo `src/Api/API-Berruti/API-Berruti/` salvo indicación) |
|---|---|---|
| `LimiteAutenticacion` | Exige HTTPS, pone `Cache-Control: no-store` y sanea errores en `/api/autenticacion` y en toda solicitud Bearer. **No limita la cantidad de intentos.** | `Security/Authentication/LimiteAutenticacion.cs` |
| `AutenticacionService` | Ingreso y alta | `Services/Authentication/AutenticacionService.cs` |
| `EmisorJwt`, `ConfiguracionJwt` | Firma y parámetros del token | `Security/Authentication/` |
| `CuentasRepository` | Crea roles y usuarios (único punto que escribe el hash) | `Repositories/Authentication/CuentasRepository.cs` |
| `ContadoresRepository`, `Correlativo` | IDs prefijados dentro de la transacción del alta | `Repositories/Authentication/`, `Services/Identifiers/` |
| `UsuariosAdministracionRepository` | Directorio y cambio de rol con auditoría | `Repositories/Administration/UsuariosAdministracionRepository.cs` |
| `AuditoriaCatalogoExtensions` | Guardado común de cambio más auditoría para el catálogo operativo | `Repositories/Administration/AuditoriaCatalogoExtensions.cs` |
| `AgenciasController`, `AgenciasService`, `AgenciasRepository` | Agencias y vínculo de cada vendedor | `Controllers/`, `Services/` y `Repositories/Administration/` |
| `MostradorService`, `MostradorRepository` | Autorización de mostrador contra la base | `Services/Operational/`, `Repositories/Operational/` |

## Depende de / lo usan

- Usa: MySQL, `IPasswordHasher<Usuario>` de ASP.NET Core Identity (solo el hasher) y `AddJwtBearer`.
- Lo usan: todas las funcionalidades con `[Authorize]`, entre ellas [compra y pagos](../compra-y-pagos/README.md) y el [asistente](../asistente/README.md). El catálogo y los abonos escriben en `auditoria_administrativa`.

## Ver también

[Datos](data.md) · [Flujos](flows.md). No hay `states.md`: ninguna entidad de esta funcionalidad tiene un ciclo de vida. `usuario.activo` se lee pero ningún código de la aplicación lo cambia, y cambiar un rol es una sustitución, no una máquina de estados. El estado de sesión de cada cliente está en [flujos](flows.md#sesión-en-cada-cliente).

## Hallazgos

- No existe límite de intentos de ingreso ni de alta: `LimiteAutenticacion` no lo hace pese al nombre y `Program.cs` no registra un rate limiter. Coincide con [contratos de autenticación](../../../reference/auth-contracts.md).
- `LimiteAutenticacion` atrapa cualquier excepción no manejada de **toda** solicitud Bearer y responde `autenticacionNoDisponible`, aunque la falla no sea de autenticación.
- No hay camino en la aplicación para desactivar una cuenta: `Usuario.Activo` solo se lee (`AutenticacionService.IngresarAsync` y repositorios operativos).
- La regla del último administrador cuenta membresías `Administrador` sin mirar `activo` (`UsuariosAdministracionRepository.AsignarRolAsync`).
- La Web muestra el `mensaje` de un `409` JSON (concurrencia al asignar rol, nombre de agencia repetido, cuenta no vendedora). El último administrador y el rol inexistente responden `Conflict()` sin `mensaje`, así que la Web muestra el texto genérico.
- Mobile no conoce el rol `Vendedor`: rechaza ese ingreso con «Respuesta inválida del servidor. Reintentá.». Los vendedores no usan Mobile (fuera del alcance de FIN-045).
- La auditoría no cubre todas las escrituras administrativas. Ver [flujos](flows.md#auditoría-de-catálogo-y-abonos).

## Preguntas abiertas

- ¿Se quiere limitar los intentos de ingreso y alta? TBD (owner: equipo).
- El correo usa colación `utf8mb4_bin` y se compara exacto: dos cuentas que difieren solo en mayúsculas son distintas. ¿Es intencional? TBD (owner: equipo).
- ¿Las escrituras sin auditoría listadas en flujos deben auditarse? TBD (owner: equipo).
- ¿Cuánto se conservan cuentas y auditoría, y cómo se eliminan? TBD (owner: equipo).
