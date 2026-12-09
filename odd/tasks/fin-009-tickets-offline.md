# FIN-009 — Tickets disponibles sin conexión y aviso de conectividad en Mobile

## Objetivo y problema

Permitir que un pasajero autenticado consulte la última lista de tickets obtenida de la API cuando la red falla, vea cuándo se actualizó y pueda abrir su QR en modo lectura. La pantalla debe conservar la distinción entre una copia posiblemente obsoleta y la validación autoritativa, que continúa requiriendo API.

## Alcance autorizado y restricciones

- Cambiar Mobile, sus pruebas, `docs/explanation/offline-first-mobile.md` y solo el registro FIN-009 de `docs/tasks.json`; crear este documento de seguimiento.
- Dependencias autorizadas únicamente: `@react-native-async-storage/async-storage` y `@react-native-community/netinfo`, instaladas con el Expo CLI local compatible.
- No persistir token, correo, contraseña, datos de pago ni sesión. Tras reiniciar, el usuario debe autenticar online antes de que el caché se presente.
- No admitir compra, pago, validación QR, abonos ni publicaciones de ubicación offline. QR cacheado no prueba vigencia.
- Mantener FIN-009 en `in_progress`; la revisión manual cruzada por Diego queda pendiente y no se marca como completada.
- Límite rígido del usuario: **adiciones + eliminaciones reales de cada rama, incluido lockfile, documentación y pruebas: ≤400 líneas**. La captura inicial completa midió 401; el usuario autorizó dos cortes funcionales en cadena, estrategia `feature-branch-chain`, sin push ni PR. No recortar pruebas/documentación ni crear una tercera rama.
- No tocar Web, API, base de datos, configuración ajena a Mobile, PR, push, ramas ajenas ni MVP-007/MVP-008.

## Ruta y evidencia

- Tarea estable: dos work units `T1` y `T2`, ruta delegada directa. `T1` en `feature/fin-009-connectivity` desde `main` `ecb2eac65468f9241366e24a14dd05a4c9d7ff16`; `T2` en la rama existente `feature/fin-009-tickets-offline` sobre el commit de T1. Sin actualizar `main` de nuevo.
- FIN-009 depende de MVP-005, verificada `done` en `docs/tasks.json` antes de iniciar.
- Base observada: `ecb2eac65468f9241366e24a14dd05a4c9d7ff16`; estado inicial limpio. La rama anterior `feature/mvp-008-academic-demo-label` y las otras refs se preservaron.
- El trabajo solo comienza después de comprobar el flujo de servicio/UI y contexto de sesión existentes.

## Checklist

- [x] T1 — Añadir NetInfo y montar aviso global de conectividad como hermano de Tabs, sin tocar AppHeader ni cambiar solicitudes; estado desconocido no se anuncia como offline y se conserva el reintento existente. Incluye solo los archivos de conectividad, su dependencia resuelta y documentación de seguimiento.
- [x] T1 — Verificar `npm run typecheck`, `git diff --check`, integridad de lockfile y ≤400 líneas; registrar commit base de la cadena. Commit: `140e5c8` (`feat(mobile): add global connectivity status`); T1 `git diff --numstat main`: +98/-6, total 104. `npm run typecheck`, `git diff --check`, Node JSON parse y package manifest/lock root match pasaron. `python -m json.tool`/project convention checks y native assess encontraron acceso denegado; assess emitió `risk=high`, `review_due=true/high_risk`; revisión manual de dispositivo pendiente.
- [x] T2 — Añadir caché tipado y pruebas first: reemplazo incluso con lista vacía, aislamiento por sujeto, logout/cambio de cuenta, carreras tardías, esquema inválido y almacenamiento fallido; las pruebas cubren estos casos.
- [x] T2 — Integrar guardado de respuestas exitosas y recuperación segura a Tickets; conservar QR desde copia y mostrar fecha/aviso de obsolescencia. Fallos 400/401/403/configuración no se presentan como caché autenticada.
- [x] T2 — Limpiar caché al logout/cambio de cuenta con protección contra escrituras tardías después de descartar sesión; no persistir credenciales.
- [x] T2 — Actualizar documentación de límites offline y evidencia FIN-009 sin cambiar ninguna otra tarea del backlog.
- [x] T2 — Ejecutar verificaciones acordadas, revisar diff y conteo de T2 ≤400; registrar commit dependiente y dejar revisión manual pendiente. Commit de código: `99c1c5d` (`feat(mobile): cache passenger tickets offline`), base T1 `b8fe171`, +314/-25 = 339 líneas; el diff final de T2 incluye el commit de evidencia y suma +316/-27 = 343. Suite enfocada 54/54; `npm run typecheck`, `git diff --check` y JSON/lock validados con Node pasaron. Las herramientas Python de JSON/convenciones no estuvieron disponibles (acceso denegado); el native assess también quedó sin evaluar (`risk=high`, `review_due=true`). Prueba manual en dispositivo y revisión cruzada de Diego pendientes.
- [x] Corrección acotada T2 — La revisión independiente detectó que el aviso de copia cacheada no permitía recargar la respuesta del servidor sin salir de la pantalla. Se agregó `Reintentar` al mismo `Banner`, enlazado a `load`, y una aserción focalizada sobre ese contrato. `node --test tests/MobileTickets/tickets.test.mjs` pasó 14/14 y `npm run typecheck` pasó. El assess del parent, antes de la corrección y con T2 en 343 líneas, informó `risk=medium`, `review_due=false`, `under_budget`; no se inició native review. Diff final actualizado: 349 líneas.

## Aceptación

1. Sin red se presenta solo la última lista completa cacheada por el pasajero autenticado, su fecha/hora y aviso de posible obsolescencia; una respuesta 200 reemplaza la copia, incluso cuando está vacía.
2. El QR existente puede mostrarse desde la copia, claramente obsoleta; autorización y validación siguen online y autoritativas.
3. Al salir/cambiar de cuenta no se puede leer el caché anterior ni una escritura tardía puede recrearlo.
4. NetInfo diferencia conectividad observada/no observada/desconocida; cada pantalla que dependa de API mantiene reintento, y errores no-red del servidor siguen visibles.
5. No se guardan secretos, credenciales ni pagos; la sesión sigue en memoria.
6. Cada rama del feature chain ≤400 líneas cambiadas y ambas son compilables por separado. Tarea permanece `in_progress` hasta confirmación humana de la revisión cruzada.

## Verificación

- RED/GREEN: `node --test tests/MobileTickets/tickets.test.mjs tests/MobileTickets/offline-cache.test.mjs tests/MobileAuthentication/session.test.mjs` (el archivo offline nuevo solo si se crea).
- Tipo: `npm run typecheck` desde `src/Mobile`.
- Convenciones: ejecutar `python scripts/check_project_conventions.py` solo si la ayuda confirma un alcance Mobile aplicable.
- Integridad: `python -m json.tool docs/tasks.json`, `git diff --check`, diff por archivo y conteo de adiciones + eliminaciones de `git diff main...HEAD`.
- No se autorizan suites API/Web/DB ni afirmar recorrido manual de dispositivo. El QR offline manual queda pendiente si no existe un dispositivo disponible.

## Progreso y siguiente paso

Inicio: `2026-12-06T18:05:42-03:00`. Stash verificado y retenido como respaldo. T1: `feature/fin-009-connectivity` desde `ecb2eac`, commits `140e5c8` + `b8fe171`; su diff final es 104 líneas. T2: `feature/fin-009-tickets-offline` basado en `b8fe171`, último commit funcional `2cdf746`; diff final actual con documentación: 355 líneas. `npm run typecheck` pasó en T1 y T2 y tras la corrección; suite original 54/54 y prueba focalizada posterior 14/14; verificaciones estáticas de diff, JSON y lock pasaron antes del ajuste documental. La primera invocación de assess de T2 quedó sin acceso; el assess del parent, previo a la corrección y con 343 líneas, fue `risk=medium`, `review_due=false`/`under_budget`. El assess de T1 reportó acceso denegado y `risk=high`; no se inició native review. Stash original se conserva. FIN-009 sigue `in_progress`.

### Bloqueo de entorno y validación manual pendiente

- En la terminal inspeccionada no estuvieron disponibles la URL de API Mobile, la configuración privada de API ni una conexión JWT. No se confirmó ejecución de API/MySQL ni una cuenta de pasajero con tickets. Esto describe solo la terminal inspeccionada; no demuestra que no existan otras configuraciones.
- No se hizo recorrido en dispositivo. Pendiente: iniciar sesión online y obtener tickets para poblar la copia; desactivar la red y confirmar lista, hora, aviso de posible obsolescencia y QR mostrado en modo lectura; reconectar y usar `Reintentar` para solicitar datos actuales; cerrar sesión o cambiar de cuenta y comprobar visualmente que no aparezca la copia anterior; reiniciar y confirmar que debe autenticarse online antes de acceder a la copia, conforme a D3.
- La comprobación visual de logout no prueba el borrado físico del almacenamiento; los tests automatizados solo verifican el comportamiento implementado en su harness. No se escaneó ni validó QR en esta revisión; su validación sigue siendo online. Revisión cruzada de Diego pendiente. No marcar FIN-009 como `done` hasta contar con evidencia manual y revisión.

## Archivos relevantes

- `docs/tasks.json` — backlog oficial; registrar inicio FIN-009 únicamente.
- `docs/explanation/offline-first-mobile.md` — límites offline ya aprobados y restricciones de autoridad.
- `src/Mobile/src/services/Tickets/TicketsService.ts` / `MyTickets.tsx` — fetch/estado y UI existente de tickets.
- `src/Mobile/src/context/AppServicesContext.tsx` / `AuthenticationService.ts` — ciclo de vida de servicios, epoch y descarte de sesión.
- `tests/MobileTickets/tickets.test.mjs`, `tests/MobileAuthentication/session.test.mjs` — harnesses Node existentes.
