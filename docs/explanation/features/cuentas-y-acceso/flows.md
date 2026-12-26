---
title: Cuentas y acceso — flujos
owner: TBD
sources:
  - src/Api/API-Berruti/API-Berruti/Controllers/AuthenticationController.cs
  - src/Api/API-Berruti/API-Berruti/Controllers/Administration/UsuariosController.cs
  - src/Api/API-Berruti/API-Berruti/Services/Authentication/**
  - src/Api/API-Berruti/API-Berruti/Repositories/Authentication/**
  - src/Api/API-Berruti/API-Berruti/Repositories/Administration/**
  - src/Api/API-Berruti/API-Berruti/Repositories/Catalogo/CatalogoAdministracionRepository.cs
  - src/Api/API-Berruti/API-Berruti/Repositories/Catalogo/GeneracionServiciosRepository.cs
  - src/Api/API-Berruti/API-Berruti/Repositories/Operational/AbonosRepository.cs
  - src/Web/Web-App/Web-App/Services/Authentication/**
  - src/Mobile/src/services/Authentication/**
verified: 6422ca7
status: current
---

# Flujos

Los códigos y cuerpos HTTP completos están en [la referencia de la API](../../../reference/api.md) y [errores](../../../reference/errors.md).

## Alta de pasajero

```mermaid
sequenceDiagram
    autonumber
    actor V as Visitante
    participant C as Cliente
    participant API
    participant DB as MySQL
    V->>C: nombre, correo, contraseña
    C->>API: POST /api/autenticacion/registro
    alt datos inválidos
        API-->>C: 400 DataAnnotations
    else correo ya registrado
        API->>DB: buscar correo
        API-->>C: 409 correoRegistrado
    else correo libre
        API->>DB: buscar rol Pasajero
        API->>DB: transacción: contador US- FOR UPDATE, usuario y usuario_rol
        alt confirmado
            API-->>C: 201 sin token
            C-->>V: volver al ingreso con el correo cargado
        else índice único ganado por otra alta
            API->>DB: rollback y volver a buscar el correo
            API-->>C: 409 correoRegistrado
        else falta el rol, el contador o vence un bloqueo
            API-->>C: 500 autenticacionNoDisponible
        end
    end
```

- **No hay clave de idempotencia ni reintento automático.** `uq_usuario_correo` impide duplicados. Si el `201` se pierde y la persona reintenta, recibe `409 correoRegistrado` aunque la cuenta la haya creado ese primer envío: puede ingresar.
- `RegistroCliente` (Web) y `AuthenticationService.register` (Mobile) rechazan un segundo envío mientras hay uno en curso y borran la contraseña del formulario al enviarla. Mobile además valida los campos antes de enviar (`validateRegistration`).
- La Web pasa el correo a `/ingreso` en memoria del circuito (`RegistroPendiente`), no en la URL.

## Ingreso

```mermaid
sequenceDiagram
    autonumber
    participant C as Cliente
    participant L as LimiteAutenticacion
    participant API
    participant DB as MySQL
    C->>L: POST /api/autenticacion/ingreso
    alt sin HTTPS
        L-->>C: 400 httpsRequerido
    else HTTPS
        L->>API: continuar
        API->>DB: buscar usuario por correo
        alt inexistente, inactivo, correo distinto, contraseña o hash inválido
            API-->>C: 401 ingresoRechazado
        else credenciales correctas
            API->>DB: leer roles
            alt exactamente un rol válido
                API-->>C: 200 identificador, rol, token, venceEnUtc
            else cero o varios roles
                API-->>L: excepción
                L-->>C: 500 autenticacionNoDisponible
            end
        end
    end
```

No hay límite de intentos ni bloqueo de cuenta. Los datos con formato inválido reciben `400` antes de consultar la base.

## Sesión en cada cliente

| | Web (`SesionCliente`) | Mobile (`AuthenticationService`) |
|---|---|---|
| Dónde vive el token | Memoria del circuito Blazor (servicio scoped), sin cookie ni almacenamiento del navegador | Memoria de la instancia creada en `AppServicesContext` |
| Se pierde | Al recargar la página o cerrar la pestaña | Al cerrar la app o desmontar la raíz (`discard`) |
| Vencimiento local | `Estado.Autenticada` compara `venceEnUtc` con el reloj. Al ingresar rechaza un vencimiento mayor a 7 días más 5 minutos | `getState` descarta el token al llegar `venceEnUtc` |
| Un `401` de la API | Descarta la sesión | Descarta el token usado (no borra una sesión más nueva) |
| Salida | `POST /salida`. Descarta solo con `204` | `POST /salida`. Sin confirmación queda `logoutPending` y ofrece reintentar o descartar el token local |
| Timeout | 15 s (`HttpClient` «Autenticacion») | 20 s |

Cerrar sesión no revoca el token en el servidor. Restablecer la contraseña o cambiar el rol sí invalida los anteriores: ver [ADR 0005](../../adr/0005-jwt-sin-estado.md). El rol guardado en el cliente solo decide qué mostrar (`EstadoSesion`, `visibleTabs`).

## Asignación de rol

```mermaid
sequenceDiagram
    autonumber
    actor A as Administrador
    participant W as Web
    participant API
    participant DB as MySQL
    A->>W: elegir rol y confirmar
    W->>API: PUT /api/administracion/usuarios/{id}/rol
    API->>DB: buscar objetivo, actor y rol
    alt objetivo inexistente
        API-->>W: 404
    else actor inexistente
        API-->>W: 401
    else rol no sembrado
        API-->>W: 409
    else encontrados
        API->>DB: bloquear usuario, administradores si aplica y membresía
        alt ya tiene ese rol
            API-->>W: 200 cambioRealizado false, sin auditoría
        else es el último administrador
            API->>DB: rollback
            API-->>W: 409
        else cambia
            API->>DB: borrar membresía, insertar la nueva con auditoría asignar_rol e incrementar version_credencial
            API->>DB: commit
            API-->>W: 200 cambioRealizado true
        end
    end
    Note over API,DB: 1205, 1213 o duplicado de membresía responden 409, se reintenta a mano
```

- Cambio y auditoría van en la misma transacción. `detalle_seguro` guarda el rol nuevo, no el anterior.
- Si la cuenta tenía agencia (era vendedora), el cambio borra el vínculo y agrega `desvincular_agencia` en esa transacción.
- Vincular una agencia (`PUT …/usuarios/{id}/agencia`) bloquea la fila del usuario antes de leer su rol, en el mismo orden que la asignación de rol: ambas operaciones se serializan y no queda un vínculo en una cuenta que dejó de ser vendedora.
- La Web pide confirmación y ofrece «Reintentar» si falla (`AdministracionUsuarios.razor`). El selector empieza en el rol vigente y «Asignar» queda deshabilitado hasta elegir otro. Si la cuenta tiene agencia, la confirmación avisa que el vínculo se va a quitar.

## Agencias y mostrador en la Web

- `/admin/agencias` lista, crea y renombra agencias. Valida el nombre (obligatorio, hasta 100 caracteres) antes de enviar y muestra el `mensaje` de la API si está repetido.
- En `/admin/usuarios`, cada vendedor muestra su agencia por nombre y permite vincularla o reemplazarla.
- Al ingresar, un vendedor llega a `/mostrador`, que muestra su agencia (`GET /api/mostrador/agencia`). Ante `vendedorSinAgencia` o `vendedorNoAutorizado` muestra el mensaje de la API y ofrece «Reintentar»; ante `401` cierra la sesión. La venta todavía no existe (FIN-045-03).
- Un cambio de rol cierra las sesiones de la cuenta: la transacción incrementa `usuario.version_credencial` y los JWT anteriores reciben `401`. El ingreso lee la versión antes que el rol, así que un ingreso simultáneo no combina el rol anterior con la versión nueva. Algunas rutas además consultan el rol en la base: ver [roles y permisos](../../../reference/roles-permissions.md).

## Auditoría de catálogo y abonos

```mermaid
sequenceDiagram
    autonumber
    participant S as Service
    participant R as Repository
    participant DB as MySQL
    S->>R: cambio y actor (identificador público del token)
    R->>DB: resolver usuario_id del actor
    alt el actor no existe
        R-->>S: excepción, no se confirma nada
    else existe
        R->>DB: cambio más fila de auditoría en un SaveChanges o transacción
        alt falla o hay conflicto
            DB-->>R: error
            R-->>S: se descarta el cambio y su auditoría
        else confirmado
            DB-->>R: ok
        end
    end
```

| Camino | Qué audita |
|---|---|
| `AuditoriaCatalogoExtensions.GuardarConAuditoriaAsync` | Alta y cambio de paradas. Alta, cambio y baja de tramos, servicios y tarifas. Alta y cambio de agencias, dentro de una transacción explícita |
| `AgenciasRepository.VincularAsync` | Vincular o reemplazar la agencia de un vendedor |
| `CatalogoAdministracionRepository` | Feriados, excepciones y salidas del catálogo. Sin cambios no escribe evento |
| `GeneracionServiciosRepository` | Tramos y servicios nuevos generados |
| `AbonosRepository` | Asignar, renovar, suspender y reactivar. Repetir suspender o reactivar no agrega evento |

**Sin auditoría** (hallazgo): baja de parada (`ParadasService.EliminarAsync`), bloques y rutas del catálogo (`CatalogoAdministracionService`), cambio de vehículo de una salida (`SalidasService.CambiarVehiculoAsync`) y las salidas y tarifas que crea la generación de servicios.

La aplicación no expone lectura de la auditoría: ver [ADR 0012](../../adr/0012-retiro-de-consultas-administrativas.md).
