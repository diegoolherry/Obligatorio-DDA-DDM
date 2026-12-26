---
title: 0005 — JWT sin estado y contraseñas con hash
owner: TBD
sources:
  - src/Api/API-Berruti/API-Berruti/Security/Authentication/**
  - src/Api/API-Berruti/API-Berruti/Services/Authentication/**
  - src/Api/API-Berruti/API-Berruti/Controllers/AuthenticationController.cs
verified: 6422ca7
status: current
---

# 0005. JWT sin estado y contraseñas con hash

- **Estado:** accepted
- **Fecha:** 2026-11-18
- **Decisores:** Diego ([decisiones de FIN-005](../../reference/auth-contracts.md#decisiones-de-fin-005-jwt-y-hash-de-contraseñas))
- **Afecta:** autenticación (API, Web, Mobile)

## Contexto

El ingreso usaba sesión de servidor con token opaco (tabla `sesion`) y contraseñas legibles en cuentas ficticias. El proyecto se limita a una demostración con cuentas ficticias.

## Decisión

JWT HS256 sin estado con vigencia de 7 días. Contraseñas guardadas como hash con `IPasswordHasher<Usuario>`. Cerrar sesión solo descarta el token en el cliente. Sin OpenIddict ni Identity.

## Alternativas consideradas

| Opción | Por qué no |
| --- | --- |
| Sesión de servidor con token opaco | Reemplazada por decisión: «JWT puro, sin estado». |
| OpenIddict | No adoptado; las fuentes no registran el motivo. |
| Identity (sistema de usuarios) | No adoptado; las fuentes no registran el motivo. |

## Consecuencias

- La API no guarda sesiones y la migración `QuitarSesion` elimina la tabla.
- **Riesgo aceptado:** un token robado, un cambio de rol o una cuenta desactivada siguen surtiendo efecto hasta el vencimiento; no hay revocación ni refresh token. Las diapositivas docentes recomiendan tokens cortos. Cambiarlo requiere una nueva decisión.

## Actualización 2026-12-26: el cambio de rol cierra las sesiones

Decisión de Diego (FIN-045-01): «Sí: cambiar el rol cierra sus sesiones». La decisión original se mantiene y queda como se registró; desde esta fecha, para el cambio de rol, rige lo siguiente. Un cambio real de rol incrementa `usuario.version_credencial` (el mecanismo que FIN-044 agregó para la recuperación de contraseña) en la misma transacción, así que los JWT anteriores de esa cuenta reciben `401` y debe volver a ingresar. No agrega consultas ni migraciones. Cerrar sesión sigue sin revocar el token y la desactivación de una cuenta no cambió.

## En el código

- [`ConfiguracionJwt.cs`](../../../src/Api/API-Berruti/API-Berruti/Security/Authentication/ConfiguracionJwt.cs): `ConfiguracionJwt.Vigencia` = 7 días.
- [`EmisorJwt.cs`](../../../src/Api/API-Berruti/API-Berruti/Security/Authentication/EmisorJwt.cs): `EmisorJwt` firma con HMAC-SHA256.
- [`ConfiguracionAutenticacion.cs`](../../../src/Api/API-Berruti/API-Berruti/Security/Authentication/ConfiguracionAutenticacion.cs): acepta solo HS256 y registra `PasswordHasher<Usuario>`.
- [`AuthenticationController.cs`](../../../src/Api/API-Berruti/API-Berruti/Controllers/AuthenticationController.cs): `Salir` responde `204` sin estado.
