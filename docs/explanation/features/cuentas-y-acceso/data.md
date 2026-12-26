---
title: Cuentas y acceso — modelo de datos
owner: TBD
sources:
  - src/Api/API-Berruti/API-Berruti/Data/BerrutiDbContext.cs
  - src/Api/API-Berruti/API-Berruti/Models/Authentication/**
  - src/Api/API-Berruti/API-Berruti/Models/Administration/**
  - src/Api/API-Berruti/API-Berruti/Repositories/Authentication/**
  - src/Api/API-Berruti/API-Berruti/Repositories/Administration/**
  - src/Api/API-Berruti/API-Berruti/Services/Identifiers/**
verified: 6422ca7
status: current
---

# Modelo de datos

```mermaid
erDiagram
    usuario ||--o| usuario_rol : tiene
    rol ||--o{ usuario_rol : agrupa
    usuario ||--o| vendedor_agencia : vende
    agencia ||--o{ vendedor_agencia : tiene
    usuario ||--o{ auditoria_administrativa : actua
    usuario {
        string usuario_id PK
        string identificador_publico UK
        string nombre
        string correo UK
        string contrasena
        bool activo
    }
    rol {
        string rol_id PK
        string nombre UK
    }
    usuario_rol {
        string usuario_id PK, FK
        string rol_id PK, FK
    }
    agencia {
        string agencia_id PK
        string nombre UK
    }
    vendedor_agencia {
        string usuario_id PK, FK
        string agencia_id FK
    }
    contador_entidad {
        string prefijo PK
        int ultimo
    }
    auditoria_administrativa {
        long auditoria_id PK
        string actor_usuario_id FK
        datetime fecha_utc
        string accion
        string recurso
        string identificador_publico_objetivo
        string detalle_seguro
    }
```

El mapeo y las restricciones están en `Data/BerrutiDbContext.cs`. No hay importes en estas tablas.

## Diccionario de datos

| Campo | Tipo | Significado | Valores válidos | Quién lo escribe |
|---|---|---|---|---|
| `usuario.usuario_id` | ascii(8) | ID interno | `US-1` a `US-50000` (`ck_usuario_id`) | `CuentasRepository.CrearUsuarioAsync` |
| `usuario.identificador_publico` | ascii(43), único | ID expuesto (claim `sub`) | 32 bytes aleatorios en Base64url | `PoliticaSesion.NuevoToken` al crear |
| `usuario.nombre` | utf8mb4(100) | Nombre visible | Vacío en cuentas anteriores a la migración | Alta (recortado) |
| `usuario.correo` | utf8mb4(254), único, `utf8mb4_bin` | Identificador de ingreso | Correo válido, comparado exacto | Alta |
| `usuario.contrasena` | utf8mb4(255) | Hash con sal de `IPasswordHasher<Usuario>` | Nunca texto legible | `CrearUsuarioAsync` |
| `usuario.version_credencial` | int | Versión que debe llevar el JWT | Desde 0 | `RecuperacionRepository` (restablecer) y `UsuariosAdministracionRepository` (cambio real de rol) |
| `usuario.activo` | bool | Cuenta habilitada | 0 o 1, por defecto verdadero en el modelo | Solo el alta. Ningún código lo cambia después |
| `rol.rol_id` | ascii(8) | ID del rol | `RO-1` a `RO-50000` | `CuentasRepository.CrearRolAsync` (siembra `ReinicioLocal`) |
| `rol.nombre` | utf8mb4(13), único | Rol | `Pasajero`, `Cobrador`, `Administrador`, `Vendedor` (`ck_rol_nombre`) | Igual; en una base ya sembrada, `Vendedor` lo inserta la migración `VendedoresAgencias` |
| `usuario_rol` | clave compuesta | Rol del usuario. `ux_usuario_rol_usuario_id` permite uno solo | — | Alta y `UsuariosAdministracionRepository.AsignarRolAsync` (borra e inserta) |
| `agencia.nombre` | utf8mb4(100), único | Nombre de la agencia | No vacío; sin distinguir mayúsculas ni tildes | `AgenciasRepository` |
| `vendedor_agencia` | `usuario_id` PK | Agencia de un vendedor; la clave primaria permite una sola | — | `AgenciasRepository.VincularAsync`; lo borra `UsuariosAdministracionRepository.AsignarRolAsync` al cambiar el rol |
| `contador_entidad.prefijo` | ascii(3) | Entidad numerada | `US-`, `RO-`, `SA-`, `IC-`, `PG-`, `CO-`, `CS-`, `TI-` | Siembra y migraciones |
| `contador_entidad.ultimo` | int | Último número entregado | 0 a 50000 | Ver tabla siguiente |
| `auditoria_administrativa.auditoria_id` | bigint autoincremental | ID del evento | — | MySQL |
| `auditoria_administrativa.actor_usuario_id` | ascii(8), FK | Administrador que actuó | `usuario_id` existente | Repositorios que auditan |
| `auditoria_administrativa.fecha_utc` | datetime(6) | Momento del cambio | UTC | Igual |
| `auditoria_administrativa.accion` | string(40) | Operación | p. ej. `crear`, `actualizar`, `eliminar`, `asignar_rol`, `vincular_agencia`, `desvincular_agencia`, `asignar_abonos`, `renovar_abonos`, `suspender_abonos`, `reactivar_abonos` | Igual |
| `auditoria_administrativa.recurso` | string(40) | Tipo de objetivo | p. ej. `usuario`, `agencia`, `parada`, `tramo`, `servicio`, `tarifa`, `feriado`, `excepcion`, `salida`, `asignacion_abonos` | Igual |
| `auditoria_administrativa.identificador_publico_objetivo` | ascii(43) | Objetivo afectado | ID del recurso, fecha del feriado o identificador público | Igual |
| `auditoria_administrativa.detalle_seguro` | string(64) | Resumen sin datos sensibles | Texto fijo, nombre del rol o contadores de abonos | Igual |

## Contadores

`Correlativo.Siguiente` rechaza prefijos desconocidos y falla al agotar 50000.

| Prefijo | Quién incrementa |
|---|---|
| `US-`, `RO-` | `CuentasRepository` vía `ContadoresRepository` (`SELECT … FOR UPDATE` en la transacción del alta) |
| `SA-` | `GeneracionServiciosRepository` (la siembra `ReinicioLocal` fija el valor inicial) |
| `IC-`, `PG-`, `CO-`, `CS-`, `TI-` | Repositorios de compra, ver [compra y pagos](../compra-y-pagos/README.md) |

## Retención

TBD (owner: equipo). No se encontró código que borre usuarios ni auditoría; las FK usan `Restrict`.
