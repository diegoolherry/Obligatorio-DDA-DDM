# FIN-023 — Crear cuenta de pasajero en Web y Mobile

Rama `feature/fin-023-crear-cuenta`, worktree `.worktrees/fin023`. Backlog: `docs/tasks.json` FIN-023 (Diego, revisa Enzo).
Riesgo: item 1 (migración de `usuario`) e item 2 (autenticación) → verificación independiente obligatoria.

## Specs

- **S1** (criterio 1): «Desde Web y Mobile, una persona crea una cuenta con nombre, correo y contraseña, y después puede iniciar sesión como pasajero.»
- **S2** (criterio 2): «La API valida los datos con DTO propios, rechaza un correo ya registrado con un error claro sin crear otra cuenta, guarda la contraseña solo como hash con IPasswordHasher y asigna siempre el rol pasajero, ignorando cualquier rol enviado por el cliente.»
- **S3** (criterio 3): «Pruebas automatizadas cubren el correo duplicado, la contraseña guardada como hash y que el cliente no puede elegir el rol.»
- **S4** (criterio 4): «Los formularios muestran validación visible, carga y error; el recorrido manual del camino feliz en Web y Mobile queda descrito en el PR.»
- **S5** (decisión L2): el nombre se guarda en una columna `nombre` de `usuario` (migración EF + script SQL en `scripts/database/`; filas existentes quedan con `''`; el seed da nombre a las cuentas demo).
- **S6** (decisión L2): después de crear la cuenta, el cliente vuelve al ingreso con el correo cargado; el alta no emite token ni abre sesión.
- **S7** (decisión L2): contraseña mínimo 8 caracteres, máximo 255.
- **S8** (contrato API derivado de S1–S7):
  - `POST /api/autenticacion/registro`, anónimo, body `{ "nombre", "correo", "contrasena" }` (cualquier otro campo, p. ej. `rol`, se ignora).
  - Validación DTO (`SolicitudRegistroDto`): nombre obligatorio, 1–100 caracteres; correo obligatorio, válido, ≤ 254; contraseña obligatoria, 8–255. 400 con los mensajes en español del DTO.
  - Éxito: `201` con `{ "correo": "<correo>", "rol": "pasajero" }`; sin token.
  - Correo ya registrado (comparación exacta, igual que el ingreso; índice único `uq_usuario_correo` también cubre la carrera): `409` con `{ "codigo": "correoRegistrado", "mensaje": "Ya existe una cuenta con ese correo." }` y sin crear usuario ni membresía.
  - Rol: siempre `Pasajero` buscado en la tabla `rol`; nunca se lee de la solicitud.

## Tasks

| ID | Specs | Ruta | Estado | Commit |
|---|---|---|---|---|
| T1 | S2, S3, S5, S7, S8 | API inline (parent) | done | 75f81f2 |
| T2 | S1, S4, S6, S7, S8 | Web Blazor (worker) | done | 619f813 |
| T3 | S1, S4, S6, S7, S8 | Mobile Expo (worker) | done | 7ea93f3 |
| T4 | S1–S8 | Verificación independiente + docs/PR | done | PR #168 |

## Log

- **L1** (pedido original, 2026-12-05): «cambiate a main, decidimos q tarea hacer y creamos en .worktree y su rama.» → eligió FIN-023; luego «dale nomas». Descripción de la tarea en el backlog: «agrega una tarea q sea añadir la parte de crear cuenta».
- **L2** (decisiones de Diego, 2026-12-05): nombre en «Columna `nombre` en `usuario`»; tras crear «Vuelve al login con el correo cargado»; contraseña «Mínimo 8 caracteres, máximo 255»; responsable «Diego (revisa Enzo)».
- **L3** (exploración): Web `Login.razor` en `/ingreso` con `SesionCliente` (cliente `Autenticacion`); Mobile pestañas expo-router, el alta va como modo dentro de la pestaña `ingreso` para no tocar `visibleTabs`; pruebas son harness de consola (`tests/AuthenticationSessions`, `tests/WebAuthentication`) y `node --test` (`tests/MobileAuthentication`).
- **L4** (T1, 75f81f2): `tests/AuthenticationSessions --unit` 99/99 PASS (22 nuevas FIN-023: 201, 409 duplicado y carrera, rol ignorado, sin token, validación DTO); `AuthenticationContracts` 58/58; `MySqlPersistence --unit` PASS. El escenario MySQL `--mysql` (hash persistido, nombre, alta→ingreso, duplicado sin consumir contador) compila pero NO se ejecutó: falta `.local/mysql-tests.json` y fixture fresca. Commit de ~350 líneas de autor + 1902 generadas (Designer de la migración).
- **L5** (T2 619f813, T3 7ea93f3): Web `/registro` con `RegistroCliente` + `RegistroPendiente` (no se extendió `ISesionCliente` para no romper fakes de otras suites); WebAuthentication 211/211, AuthenticationContracts 90/90, WebAbonos 36/36, WebMisCompras 25/25, WebPurchase 213/213, WebVehicles 22/22. Mobile modo «Crear cuenta» en `PassengerLogin`; MobileAuthentication 34/34, `npm run typecheck` exit 0 (con `node_modules` del checkout principal por junction temporal). Sin recorrido manual en navegador ni dispositivo todavía.
- **L6** (verificación independiente): sin hallazgos bloqueantes; S2, S5, S6, S8 PASS; S1/S3 (hash en MySQL)/S4 manual UNVERIFIED. Bajos corregidos: Mobile ahora rechaza contraseña solo de espacios y valida el correo con la regla de .NET `EmailAddressAttribute` (MobileAuthentication 34/34, typecheck 0). Info para el PR: el snapshot registra `Salida.Fecha` como `DateTime` (conversión ya existente en main, sin cambio en `Up()`); el `409` revela si un correo tiene cuenta y no hay límite de intentos (seguimiento posible).
- **L7** (2026-12-05, «hace el e2e en web»): Diego aplicó `AgregarNombreUsuario` en `berrutilocal` (`update-local-db.ps1 -Apply`). E2E Web con API (HTTPS 7053) y Web (HTTPS 7054) del worktree, playwright-cli: enlace «Creá una» → `/registro`; envío vacío muestra los tres obligatorios; contraseña corta muestra el error de longitud; alta válida vuelve a `/ingreso` sin correo en la URL, con correo precargado, contraseña vacía y «Cuenta creada…»; ingreso como pasajero (menú Mis compras/Mis abonos); alta repetida muestra «Ya existe una cuenta con ese correo.» con el campo marcado. HTTP directo: el intento duplicado no cambió la clave (ingreso con la otra clave 401); alta con `"rol":"administrador"` → 201 `rol: pasajero`, `Cache-Control: no-store`, e ingresa como pasajero; 400 real con el mensaje de longitud; HTTP sin TLS → 400 `httpsRequerido`. Capturas en `.local/fin023-e2e-web/`. Pendientes: recorrido Mobile y escenario `--mysql`.
- **L8** (2026-12-05): recorrido Mobile en celular con API del worktree por túnel Cloudflare (primer intento 429, segundo OK; `registro` alcanzable por el túnel). Diego: «El resto todo bien.» (reporte del usuario; sin capturas). API y túnel cerrados. Pregunta abierta de Diego: «y el tema de las cuentas de admin y cobrador. Deberian crearse desde el panel de admin o no, porque cualquiera no podria crearse una de esas cuentas.»
- **L9** (decisión de Diego): «si eso es tema de MVP-007 deja asi, no hacemos nada.» → las cuentas de cobrador/administrador no se crean por FIN-023; el personal se registra como pasajero y un administrador lo promueve con la asignación de roles de MVP-007 (PR #161). Sin tarea nueva.
- **L10** (2026-12-05, «dale segui»): push de `feature/fin-023-crear-cuenta` y PR #168 con revisión de Enzo. FIN-023 sigue `in_progress` hasta la revisión cruzada; pendiente el escenario `MySqlPersistence --mysql`.
- **L11** (2026-12-05, CI y PR #168 DIRTY): merge de `origin/main` (FIN-017) en `3f6f1c7`; único conflicto en `ReinicioLocal.cs`, resuelto conservando el reinicio de FIN-017 (catálogo completo, timeout de 120 s solo del reinicio, flujo demo diario) y la tupla `(Nombre, Correo, Rol)` con `CrearUsuarioAsync(nombre, …)` de FIN-023. La migración se regeneró sobre la cadena actual como `20261205232630_AgregarNombreUsuario` (solo `AddColumn nombre varchar(100)`; `has-pending-model-changes` sin cambios; script en `scripts/database/` sin la línea en blanco final; referencia de `docs/reference/auth-contracts.md` actualizada) en `10e21de`. `git diff --check origin/main HEAD` limpio y `docs/tasks.json` JSON válido. Pruebas: RouteCatalog 363/363, OperationalAdministration 167 PASS, PurchaseHolds 205/205, PaymentContracts 378 (0 fallos), WebAuthentication 214/214, WebPurchase 219/219, Geolocation 46/46, AbonoAssignment 221/221, DemoAdministratorPreparation 55/55, AuthenticationSessions 99/99, AuthenticationContracts 90/90, MySqlPersistence --unit PASS, WebAbonos 36/36, WebMisCompras 25/25, WebVehicles 22/22; Mobile typecheck 0 y `node --test` 154/154. Sin MySQL: el escenario `--mysql` sigue sin ejecutarse.
