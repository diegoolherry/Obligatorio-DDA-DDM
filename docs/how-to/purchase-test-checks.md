# Preparar verificaciones de compra MVP-004

Esta guía tiene dos partes: la [receta de punta a punta](#mercado-pago-test-de-punta-a-punta) con Mercado Pago TEST y su base local descartable, y la evidencia y los pasos de la suite MySQL aislada. Ningún paso de esta guía autoriza usar producción ni cobros reales; en el [despliegue de la demo](deploy-railway.md) las credenciales siguen siendo TEST.

## Estado de evidencia

- **Observado, offline/fake:** PaymentContracts 269/269; API build sin errores; WebPurchase 164/164 y build Web sin advertencias/errores; MobilePurchase 14/14 y `npm run typecheck` exit 0. Son suites deterministas, no prueban una base MySQL, HTTP integrado ni Checkout Pro real.
- **Observado, MySQL local:** con autorización limitada a `berruticomprastests` en loopback:3306 y el usuario no-root `berruti_purchase_test`, `--prepare --allow-test-db-writes` terminó con exit 0 y 12 PASS; luego `--run --allow-test-db-writes` terminó con exit 0 y 40 PASS. La preparación aplicó migraciones versionadas y seed; la suite ejercitó persistencia real. Las filas y asientos ocupados se conservaron; no se hizo reset ni limpieza.
- **Observado, E2E real Web + API + MySQL local + Checkout Pro TEST (2026-11-19, [PR #130](https://github.com/diegoolherry/Obligatorio-DDA-DDM/pull/130)):** compra aprobada con 2 tickets; verificación tardía (después del vencimiento del hold) que termina en devolución; orden sin pagar cancelada al vencer el hold. Detalle en la [receta](#mercado-pago-test-de-punta-a-punta).
- **Límites:** la suite MySQL usa órdenes controladas por DTO y no llama a Mercado Pago. El rechazo definitivo (`OTHE`) no se pudo forzar en el E2E. La compra desde Mobile no se ejecutó en ese E2E.

Las pruebas de la pantalla de compra de Mobile (`tests/MobilePurchase/standing-flow.test.mjs`, FIN-048) necesitan `npm ci` en `src/Mobile` y corren con `node --test tests/MobilePurchase/*.test.mjs` desde la raíz; sin las dependencias se omiten y la salida lo avisa con `SKIPPED`.

## Mercado Pago TEST de punta a punta

Receta para alguien que nunca lo hizo. Usa solo cuentas de prueba y la base local descartable; no hay cobros reales. Nunca pegues el token en chat, logs, capturas ni `EXPO_PUBLIC_*`.

1. **Cuentas de prueba.** En el panel de desarrolladores de Mercado Pago (país Uruguay) creá dos cuentas de prueba: una **vendedora** y una **compradora**. Guardá sus usuarios y contraseñas en un lugar privado.
2. **Aplicación.** Con la sesión iniciada como la cuenta de prueba **vendedora**, creá una aplicación de tipo Checkout Pro y copiá su access token de prueba (empieza con `APP_USR-`).
3. **Id del vendedor.** `MercadoPago__ExpectedSellerId` debe ser el id de usuario del dueño del token (la vendedora). La API consulta `/users/me` con el token y exige que el id coincida, que el usuario tenga la etiqueta `test_user` y que el sitio sea `MLU`.
4. **`.env` privado de la API.** En `src/Api/API-Berruti/API-Berruti/.env`, junto a `ConnectionStrings__Berruti` y `Jwt__Key`, agregá `MercadoPago__AccessToken`, `MercadoPago__ExpectedSellerId`, `MercadoPago__ExpectedSiteId=MLU` y `MercadoPago__TestCredentialOriginConfirmed=true`. Sin comillas ni `;` final; `scripts/start-api-local.ps1` las acepta.
5. **Base.** Con las cuentas MySQL y el permiso DDL de [bases locales](local-auth-database.md), ejecutá `scripts/reset-local-db.ps1`. Pide una contraseña ficticia para las cuentas demo ([detalle](local-database-reset.md)).
6. **API.** Ejecutá `scripts/start-api-local.ps1` (HTTPS, `https://localhost:7053`).
7. **Web.** En otra terminal, desde `src/Web/Web-App`, definí `Api__BaseUrl=https://localhost:7053/` y arrancá con el perfil `https` (ver el [tutorial](../tutorials/first-local-run.md#demo-completa)). Las compras requieren HTTPS.
8. **Comprar.** Ingresá como `pasajero.demo@example.test`, buscá Ombúes → Colonia para mañana, aceptá la cotización y elegí comprar. La API devuelve el enlace de Checkout Pro.
9. **Pagar.** Abrí ese enlace en una ventana de incógnito con la sesión de la cuenta de prueba **compradora** (nunca la vendedora). Pagá con una tarjeta de prueba de Mercado Pago y titular `APRO`, dentro de los 15 minutos del hold.
10. **Verificar.** Volvé a la pestaña de la Web y presioná **Verificar pago**. Una compra aprobada muestra la compra y sus tickets.

Con la sesión de Mercado Pago iniciada, el checkout puede no pedir el nombre del titular; en ese caso no se puede forzar un rechazo (`OTHE`).

**Observado en el E2E real del 2026-11-19** ([PR #130](https://github.com/diegoolherry/Obligatorio-DDA-DDM/pull/130)): compra aprobada con 2 tickets; verificación tardía (hold vencido) que terminó en devolución; orden sin pagar cancelada al vencer el hold. El rechazo definitivo no se observó, y la compra desde Mobile no se ejecutó en ese E2E.

## Bloqueos para la suite MySQL aislada

- `ConfiguracionAutenticacion.ValidarConexion` permite `PurchaseTests/berruticomprastests/berruti_purchase_test` solo en loopback:3306, además de los dos pares existentes. La DB y la cuenta deben crearse externamente por un DBA; la suite nunca las crea.
- `--prepare --allow-test-db-writes` requiere una base vacía (cero tablas, incluida la historia de migraciones), aplica migraciones versionadas y siembra un pasajero de prueba más el escenario operativo existente. Si falla a mitad, no limpia ni reintenta: detente y pide revisión DBA. `scripts/reset-local-db.ps1` sigue siendo destructivo y no debe usarse.
- La preparación lee `DemoSeed__Contrasena` solo tras opt-in. El flujo académico actual guarda y compara literalmente la contraseña; usa un valor de prueba desechable, nunca una contraseña real. No se imprime la contraseña; solo subject público e IDs de servicio.
- Para API, configura `ConnectionStrings__Berruti` en el proceso y usa `ASPNETCORE_ENVIRONMENT=PurchaseTests` con el listener HTTPS existente; el arranque normal no migra ni siembra. Web usa InteractiveServer, así que sus llamadas al API son server-side y no requieren CORS de navegador. El listener/certificado TLS no se validó. El túnel Cloudflare para Mobile requiere autorización separada.

## Suite MySQL: solo con fixture aislado autorizado

El modo `--run` no migra, crea esquema, reinicia ni limpia datos. Una corrida autorizada escribe compras, pagos, tickets y asientos y los conserva; no se debe repetir sobre el mismo fixture. El modo separado `--prepare` solo aplica migraciones/seed tras opt-in explícito, provisión DBA previa y confirmación de base vacía. Si encuentra tablas o falla a mitad, rehúsa y no borra datos.

La corrida autorizada usó una DB y usuario previamente provisionados; la preparación comprobó cero tablas, aplicó migraciones versionadas y reutilizó el seed/escenario existente. La salida segura de preparación se pasó privadamente al proceso de prueba; no se guardan aquí IDs de fixture. La suite no crea DB/usuario ni imprime contraseña desechable, conexión, token o QR. Esa DB ahora contiene resultados retenidos: los comandos de abajo describen el flujo para una futura DB nueva, no una invitación a repetirlo en el fixture usado.

La preparación lee `BERUTI_MYSQL_PURCHASE_TEST_CONNECTION` y `DemoSeed__Contrasena` solo después de ambos flags. El modo `--run` también requiere `BERUTI_MYSQL_PURCHASE_TEST_PASSENGER_SUBJECT`, `BERUTI_MYSQL_PURCHASE_TEST_SERVICE_NO_SEAT` y `BERUTI_MYSQL_PURCHASE_TEST_SERVICE_ASSIGNED`, configurados privadamente desde la salida segura. No leas valores de `.env` ni los pegues en comandos, documentación o chat. La conexión debe coincidir con la tupla exacta de API para `PurchaseTests` en loopback:3306.

Consulta de plan, sin leer credenciales ni crear DbContext:

```powershell
dotnet run --no-restore --project tests/MySqlPurchase/MySqlPurchase.csproj -- --plan
```

Solo después de provisión DBA y autorización explícita, prepara la base vacía una vez:

```powershell
dotnet run --no-restore --project tests/MySqlPurchase/MySqlPurchase.csproj -- --prepare --allow-test-db-writes
```

Luego configura privadamente los tres valores públicos impresos. La verificación que escribe compras es otra operación y también requiere autorización explícita:

```powershell
dotnet run --no-restore --project tests/MySqlPurchase/MySqlPurchase.csproj -- --run --allow-test-db-writes
```

La suite ejecutada cubre aprobación con dos tickets (un tramo sin asiento y otro asignado), idempotencia concurrente del mismo pago, asignación concurrente sin colisión/reuso de asiento confirmado, estado desconocido y rechazo con reintento dentro del hold original, aprobación tardía con devolución pendiente/rollback de contadores y fallo inyectado con rollback. Los órdenes son DTOs controlados: la prueba **no llama a Mercado Pago** ni demuestra que el proveedor haya completado una devolución. La ejecución observada fue `--prepare --allow-test-db-writes` (exit 0, 12 PASS) seguida por `--run --allow-test-db-writes` (exit 0, 40 PASS). Las filas y asientos ocupados permanecen; el fixture ya no es fresco y el guard debe rechazar un nuevo prepare. No repitas la suite sobre esta DB.

**Cancelación de un intento de compra (FIN-041): comprobaciones nuevas, sin ejecutar.** `tests/MySqlPurchase/CancelacionIntentoChecks.cs` agrega a `--run` comprobaciones de `CancelacionesIntentoRepository.ExpirarHoldAsync` contra MySQL real, leyendo después lo guardado:

- **(a) Sin pago.** El hold pasa a vencido (sigue posterior a `creado_utc`, por `ck_intento_compra_plazo`) y otro pasajero puede tomar de inmediato el mismo asiento, que antes estaba ocupado.
- **(b) Pago o compra vivos.** Con un pago `Pendiente`, `Desconocido`, `Aprobado` o `DevolucionPendiente`, o con una compra confirmada, la cancelación se rechaza (`CancelacionIntentoNoPermitidaException`) y el hold, los pagos y la compra quedan sin cambios.
- **(c) Pago terminal.** Con un pago `Rechazado` o `Devuelto` la cancelación se permite, el hold vence y la fila del pago no cambia.
- **(d) Ajeno o inexistente.** Un pasajero ajeno o un intento desconocido dan `KeyNotFoundException`, sin cambios.
- **(e) Hold ya vencido.** No falla y no modifica nada.
- **(f) Orden de bloqueos, en ambos sentidos.** Una transacción con `SELECT ... FOR UPDATE` sobre `intento_compra` hace esperar a la cancelación: si esa transacción inserta un pago `Pendiente`, la cancelación se rechaza y el hold no vence; si confirma sin pago, la cancelación vence el hold (control). En el sentido inverso, tras cancelar, `PagosRepository.ReservarAsync` falla con `CotizacionNoDisponibleException` sin crear pago; un intento sin cancelar sí reserva (pago `Desconocido`) y entonces la cancelación se rechaza.

Reutilizan `DisponibilidadFixture` (por eso `DemoSeed__Contrasena` es obligatoria, además de las variables de `--run`) y, para el orden inverso, el fixture externo de compra con cotización real; no llaman a Mercado Pago. Las filas se conservan, sin limpieza. **Ejecutadas el 2026-12-13** (Diego, FIN-041): sobre una `berruticomprastests` recreada vacía, `--prepare --allow-test-db-writes` seguido de `--run --allow-test-db-writes` terminó con «MySQL purchase integration checks passed», todas las comprobaciones en PASS según el reporte de Diego; no se registró el conteo. Las cifras de 40 PASS de arriba corresponden a la corrida anterior y no las incluyen. Esa base vuelve a tener filas retenidas: no repitas la suite sobre ella.

| Escenario por verificar | Resultado requerido | Evidencia disponible / pendiente |
| --- | --- | --- |
| Aprobación en ambos clientes | API confirma; una compra, dos tickets distintos, primer tramo sin asiento y segundo con asignación automática. | Persistencia con DTO aprobado verificada en MySQL (40 PASS); falta Checkout Pro TEST y recorrido UI real. |
| Rechazo y resultado desconocido | Cero tickets; desconocido bloquea otro pago; solo rechazo definitivo permite reintento con el mismo vencimiento original. Un fallo previo al envío de la orden (identidad TEST o datos inválidos) deja el pago rechazado, no desconocido; un fallo posterior al POST sigue siendo desconocido. | Verificado en MySQL con órdenes controladas; falta transacción real TEST. |
| Aprobación tardía | Sin compra/tickets; devolución pendiente con clave estable y sin avance de contadores de emisión. | Persistencia/rollback verificados en MySQL; no acredita que Mercado Pago complete una devolución. |
| Hold vencido con orden sin pagar (`created`) | Al sincronizar, la API cancela la orden en Mercado Pago una sola vez (clave de idempotencia estable por pago) y deja el pago `Rechazado` sin URL de checkout; el pasajero puede iniciar otro intento. Con el hold vigente no se cancela; si la cancelación falla o la orden está en curso o con pago, el pago queda como estaba. | Cubierto por pruebas `PaymentContracts` con respuestas HTTP simuladas; falta recorrido real TEST (intento con orden `created` y hold vencido). Pendiente del acuerdo de Enzo. |
| Reconciliación repetida/concurrente y asientos | Mismo pago conserva compra/tickets/contadores; reservas simultáneas no solapan ni reutilizan asiento confirmado tras vencer el hold. | Verificado por suite MySQL (40 PASS); filas y asientos quedan retenidos y no se debe repetir sobre el fixture. |
| Propiedad y sesión | Pasajero B no puede consultar ni conservar en UI la compra/selección en caché de A tras cerrar sesión e ingresar como B. | API/servicios tienen pruebas fake; invalidación de UI se verificó estructuralmente, no con render ni servidor integrado. |
| Cotización cambiada | Mostrar precio actualizado, exigir nueva aceptación explícita y conservar el vencimiento original del intento. | Cliente/controlador cuentan con pruebas deterministas; el recorrido real queda pendiente. |

**Correos simulados (FIN-043): comprobaciones ejecutadas en MySQL local.** El 2026-12-23 (UTC), sobre una instancia descartable nueva de MySQL 26.7.0 en loopback:3306, `--prepare` terminó con exit 0 y 12 PASS, y `--run` con exit 0 y 513 PASS, incluidas las 17 comprobaciones de correos. Usan órdenes controladas: no prueban devoluciones reales del proveedor ni el envío de correos, que es simulado. `--run` comprueba además en `correo_saliente`: un correo por compra (destinatario, contenido, sin QR), sin duplicados en reintentos ni en primeras confirmaciones concurrentes, ninguno tras una reversión (también cuando falla después de escribir el correo y antes del commit), uno por devolución (también concurrente y después de una compra) y que un correo duplicado rechazado por la base revierte la confirmación completa. Sobre una base ya preparada sin esa migración, `--prepare --allow-test-db-writes` aplica `CorreoSaliente` si es la única pendiente o está dentro de la lista cerrada de cada suite.

**Recuperación de contraseña (FIN-044): comprobaciones ejecutadas en MySQL local.** El 2026-12-23 (UTC), sobre una instancia descartable de MySQL 26.7.0 en loopback:3306, `tests/MySqlPurchase --run` terminó con exit 0 y 591 PASS, 78 de ellas de recuperación por HTTP real (Kestrel de loopback): respuestas idénticas, límites exactos de 1 y 30 minutos, solo el hash guardado, reemplazo y reutilización, reversión con falla inyectada después de escribir, pedidos y restablecimientos concurrentes, un solo commit por restablecimiento, fallos de guardado y entrega con la misma respuesta `202`, ingresos con la contraseña anterior en carrera con el restablecimiento, `401` para JWT anteriores y `503` fuera de Development sin abrir conexión. No prueba envío de correo (simulado) ni un entorno desplegado. `--prepare` aplicó `RecuperacionContrasena` sobre una base ya preparada sin esa migración.

## Suite MySQL de abonos (MVP-006, T2b)

`tests/MySqlAbonos` comprueba contra MySQL real el descuento atómico de abonos del cobrador y los caminos reales de `AbonosRepository` (F-B de la verificación de T2a). Sigue el estilo de `tests/MySqlTicketValidation`: `--plan` (por defecto) no lee variables ni abre conexiones; `--prepare` y `--run` exigen `--allow-test-db-writes`; la conexión debe ser la pareja exacta de `PurchaseTests` (`berruticomprastests`, usuario no-root `berruti_purchase_test`, loopback:3306) y el arranque verifica `DATABASE()` y `CURRENT_USER()` antes de escribir. **Ejecutada el 2026-12-23 (UTC)** sobre una instancia descartable nueva de MySQL 26.7.0 en loopback:3306: `--run` terminó con exit 0 y 126 PASS.

Qué usa: solo `BERUTI_MYSQL_PURCHASE_TEST_CONNECTION` y `DemoSeed__Contrasena` (para las cuentas de prueba). No necesita los identificadores de servicio de `MySqlPurchase`: crea sus propias paradas, tramos, servicios y cuentas con sufijos únicos. Las filas se conservan; no hay limpieza y no hay que repetirla para validar otra corrida (cada corrida usa filas nuevas).

1. **Base.** Con una base `berruticomprastests` **nueva y vacía** (provisión DBA previa, como en la sección anterior), `tests/MySqlPurchase --prepare --allow-test-db-writes` aplica todas las migraciones, incluida `AbonosAsignacion`, y deja las cuentas y los contadores. La base ya usada en la corrida del 2026-11-25 se preparó antes de esa migración: sobre ella, el paso 2 aplica la única migración pendiente.
2. **Solo si faltan `AbonosAsignacion` y/o `ValidacionesProcesadas` (MVP-006 L18, `idValidacion`):** `--prepare` aplica únicamente esas migraciones pendientes, en ese orden (lista cerrada: `[AbonosAsignacion, ValidacionesProcesadas]`, `[ValidacionesProcesadas]` o `[AbonosAsignacion]`); rehúsa si no hay migraciones aplicadas (hay que preparar la base con `MySqlPurchase`) o si hay cualquier otra pendiente. Una base que ya tiene `AbonosAsignacion` aplicada solo necesita `ValidacionesProcesadas`.
3. **Corrida.** Con las dos variables configuradas en el proceso (sin pegar valores en comandos, documentos ni chat):

```powershell
dotnet run --no-restore --project tests/MySqlAbonos/MySqlAbonos.csproj -- --plan
dotnet run --no-restore --project tests/MySqlAbonos/MySqlAbonos.csproj -- --prepare --allow-test-db-writes
dotnet run --no-restore --project tests/MySqlAbonos/MySqlAbonos.csproj -- --run --allow-test-db-writes
```

Qué comprueba `--run` (sale con código 0 si todo pasa, 1 ante el primer fallo y 2 si falta el opt-in):

- **Descuento atómico.** Un escaneo válido descuenta una unidad solo de ese abono (también en el sentido contrario del tramo); tramo incorrecto, código inexistente, mayúsculas distintas y cobrador no asignado no cambian saldos; suspendido (y reactivado), mes pasado, mes futuro, conjunto reemplazado y agotado se rechazan sin cambios.
- **(a) Concurrencia sobre una unidad.** Cinco rondas de ocho escaneos simultáneos sobre un abono con una unidad: exactamente un `valido`, siete `sinSaldo`, saldo final 0.
- **(b) Concurrencia con saldo k.** Ocho escaneos con saldo 3 y doce con saldo 7: exactamente k `valido`, cada uno con su saldo restante distinto, saldo final 0; dos abonos del mismo conjunto escaneados a la vez consumen cada uno solo lo suyo; escaneos simultáneos con una suspensión dejan lo descontado igual al número de `valido`.
- **(c) F-B, `AbonosRepository`.** Ocho asignaciones simultáneas del mismo pasajero, itinerario y mes guardan un único conjunto con sus dos abonos y sin huérfanos (también rechaza el sentido contrario); ocho renovaciones simultáneas del mismo conjunto: gana una y queda un único vigente; renovar un conjunto suspendido o hacia un mes ya ocupado no cambia nada; filas afectadas de la suspensión (una al suspender, idempotente al repetir, cero si el conjunto fue reemplazado o no existe); filtro de rol `Pasajero` y lectura de vigentes; `CHECK` de la base (`iniciales` 61 y 0, `saldo` −1 y mayor que `iniciales` rechazados con el error 3819; un decremento incondicional de un abono vacío rechazado; vigencia invertida y `vigente` incoherente) y único de QR (1062). Los `CHECK` exigen MySQL ≥ 8.0.16; en una versión anterior esta suite falla en vez de aceptar el esquema sin comprobarlo.

- **(d) Idempotencia `idValidacion` (L18).** Tres rondas de ocho escaneos simultáneos con el mismo `idValidacion` sobre un abono de 5 unidades: todos `valido` con saldo 4 y cuerpos idénticos, exactamente una unidad descontada y una única fila en `validacion_procesada`; un reintento posterior (UUID en mayúsculas) devuelve el cuerpo guardado sin descontar; ocho claves distintas con saldo 3 → tres `valido` y cinco `sinSaldo`; un rechazo guardado se repite igual; la misma clave de otro cobrador lanza `ValidacionDeOtroCobradorException` (`409`) sin efecto; un efecto que falla revierte también la fila de la clave (que se puede reutilizar); sin `idValidacion` no se guarda ninguna fila. Cubre abonos; el consumo de tickets bajo `idValidacion` queda cubierto solo en proceso (`tests/AbonoValidation`). Incluida en la corrida del 2026-12-23 (UTC).

Un bloqueo o interbloqueo de MySQL (1205/1213) en las asignaciones o renovaciones simultáneas se acepta como perdedor (nunca como escritura parcial); el descuento de abonos no lo tolera: ante un error de MySQL la suite falla.

## Suite MySQL de vehículos (FIN-002, T7)

`tests/MySqlVehicles` comprueba contra MySQL real el invariante de concurrencia de la reasignación de vehículo de una salida (`PUT api/administracion/salidas/{salidaId}/vehiculo`) frente a la compra de asientos. Sigue el estilo de `tests/MySqlAbonos`: `--plan` (por defecto) no lee variables ni abre conexiones; `--prepare` y `--run` exigen `--allow-test-db-writes`; la conexión debe ser la pareja exacta de `PurchaseTests` (`berruticomprastests`, usuario no-root `berruti_purchase_test`, loopback:3306) y el arranque verifica `DATABASE()` y `CURRENT_USER()` antes de escribir. **No se ejecutó todavía contra MySQL**: hasta que alguien la corra con autorización, la evidencia de esta suite está pendiente (políticas S4/S7 y contrato S9 de `odd/tasks/fin-002-vehiculos.md`).

Qué usa: `BERUTI_MYSQL_PURCHASE_TEST_CONNECTION` y `DemoSeed__Contrasena` (para el pasajero de prueba). No necesita los identificadores de `MySqlPurchase`: crea sus propias paradas, tramo, salidas, servicios y pasajero con sufijos únicos, y usa un `BerrutiDbContext` nuevo por tarea concurrente con el mismo `EsperaBloqueoInterceptor` que registra la API. Las filas se conservan; no hay limpieza.

1. **Base.** Debe estar preparada con `tests/MySqlPurchase --prepare` (o tener ya `VehiculosAsientos`). Si solo falta `VehiculosAsientos`, `--prepare` de este proyecto la aplica; la lista cerrada es exactamente `[VehiculosAsientos]` y rehúsa si no hay migraciones aplicadas o si hay cualquier otra pendiente. Nunca borra ni limpia.
2. **Corrida.** Con las dos variables configuradas en el proceso (sin pegar valores en comandos, documentos ni chat):

```powershell
dotnet run --no-restore --project tests/MySqlVehicles/MySqlVehicles.csproj -- --plan
dotnet run --no-restore --project tests/MySqlVehicles/MySqlVehicles.csproj -- --prepare --allow-test-db-writes
dotnet run --no-restore --project tests/MySqlVehicles/MySqlVehicles.csproj -- --run --allow-test-db-writes
```

Qué comprueba `--run` (sale con código 0 si todo pasa, 1 ante el primer fallo y 2 si falta el opt-in):

- **Espera de bloqueo (S9).** Una conexión toma `SELECT fecha FROM salida WHERE salida_id = @id FOR UPDATE` y la mantiene unos 5 s; mientras tanto `SalidasController.CambiarVehiculo` a VE-28 (por `SalidasService` y `SalidasRepository.ReasignarVehiculoAsync`) devuelve `409` con el mensaje genérico («No se pudo guardar porque otra operación está usando el mismo dato…») tras unos 3 s, sin excepción ni `500`. Después la salida conserva VE-46 y sus 46 asientos.
- **Carrera compra contra reasignación (S4, S9).** En cada iteración, una salida nueva de VE-46 tiene los asientos 1..22 retenidos por un intento vigente, de modo que la selección automática de la compra (`IntentosCompraRepository.CrearAsync`, que toma el menor asiento libre) obtiene el 23, que no existe en VE-22. Esa compra compite con `CambiarVehiculo` a VE-22; se repite 10 veces con la compra arrancando primero y 10 con la reasignación primero (desfase de 0 a 16 ms). Invariantes: ninguna excepción sin manejar (la compra perdedora solo puede terminar con `AsientoNoDisponibleException`); la reasignación responde `200` (todas las retenciones quedan en asientos ≤ 22 que existen y la compra no deja retención) o `409` (la salida conserva VE-46 y 46 asientos y la compra retuvo el 23); `servicio.capacidad` y la cantidad de filas de `asiento_salida` coinciden con los asientos del vehículo resultante, y toda fila de `hold_asiento` apunta a un asiento existente. Los desenlaces posibles son los dos; la suite imprime cuántas veces ganó cada uno.
- **Retención vencida (S7).** Un intento con `HoldVenceUtc` pasado y una retención en el asiento 40: el cambio a VE-22 devuelve `409` nombrando el asiento 40 y no cambia vehículo, asientos, capacidad ni la retención. Control: el cambio a VE-42 (que sí contiene el 40) se acepta y conserva la retención.

La suite no prueba permisos del rol Administrador ni el HTTP real: llama al controlador directamente. La carrera es probabilística: no garantiza haber observado ambos desenlaces en una corrida.

## Suite MySQL de venta en mostrador (FIN-045-02)

`tests/CounterSales` comprueba la venta en efectivo por HTTP contra el API real y MySQL real: autorización, idempotencia, rechazos sin efectos, carreras contra la compra web y entre vendedores, validación por el cobrador y que la venta no se pueda operar por las rutas web. La confirmación web se hace con el repositorio real y una orden simulada: no necesita Mercado Pago. Usa la misma base y variables que la suite siguiente.

```powershell
dotnet run --project tests/CounterSales -- --migrate --allow-test-db-writes
dotnet run --project tests/CounterSales -- --run --allow-test-db-writes
```

`--migrate` exige la base vacía; `--run`, la base migrada (sirve la que deja `--migrate`: los dos comandos corren en ese orden desde una base vacía). Las filas se conservan.

**Ejecutada el 2026-12-26** sobre una instancia descartable de MySQL 26.7.0: `--migrate` 12/12 PASS y `--run` 89/89 PASS en esa secuencia; `tests/CounterAuthorization` 8/8 y 94/94, `tests/MySqlPurchase` 594, `tests/MySqlAbonos` 126, `tests/MySqlAdministration` 126, `tests/MySqlTicketValidation` 32 y `tests/MySqlVehicles` 173 PASS.

**FIN-047.** La suite agrega los servicios que ya salieron en la compra web (incluida la salida durante una espera de bloqueo, también al insertar), la venta de mostrador que sale mientras se guarda, la migración interrumpida, las claves foráneas de usuario, los planes `EXPLAIN` y la migración `IndicesClavesForaneas` sobre una base poblada. El proceso del API usa como proxy una trampa local que cuenta y corta cualquier salida a la red. `--migrate` funciona con los privilegios documentados para el despliegue; `--run` necesita además `TRIGGER` (venía de antes en `CounterAuthorization`) y `LOCK TABLES`. **Ejecutada el 2026-12-26** sobre una instancia descartable de MySQL 26.7.0: `--migrate` 18/18 PASS y `--run` 123/123 PASS. Con las comprobaciones de que un pago pendiente de un viaje salido no entrega su checkout, la corrida más reciente sobre MySQL descartable dio `--migrate` 18/18 y `--run` 130/130 PASS.

## Suite MySQL de lugares parados (FIN-048-01)

`tests/StandingPlaces` comprueba por HTTP contra el API real y MySQL real los límites por segmento, la aceptación, las carreras por el último lugar o cupo, la confirmación, el máximo por modelo y la migración (incluida su recuperación).

```powershell
dotnet run --project tests/StandingPlaces -- --migrate --allow-test-db-writes
dotnet run --project tests/StandingPlaces -- --run --allow-test-db-writes
```

Usa las mismas variables que la suite de mostrador. `--migrate` exige la base vacía; `--run`, la base migrada. Las filas se conservan.

**Ejecutada el 2026-12-27** sobre una instancia descartable de MySQL 26.7.0: `--migrate` 21/21 (con los privilegios del despliegue) y `--run` 152/152 PASS.

## Suite MySQL de agencias y mostrador (FIN-045-01)

`tests/CounterAuthorization` comprueba las agencias, el rol `Vendedor` y la autorización de mostrador por HTTP contra el API real (proceso aparte en `Production`, con HTTPS declarado por un proxy simulado) y MySQL real. Usa la misma base y cuenta de `PurchaseTests`, con `BERUTI_MYSQL_PURCHASE_TEST_CONNECTION` y `DemoSeed__Contrasena`.

```powershell
dotnet run --project tests/CounterAuthorization -- --migrate --allow-test-db-writes
dotnet run --project tests/CounterAuthorization -- --run --allow-test-db-writes
```

- `--migrate` exige la base **vacía**: la deja con el esquema anterior, la puebla y aplica las migraciones pendientes.
- `--migrate` comprueba además que la siembra 2027 no quede a medias y que revertir la migración con un vendedor no borre nada. Después vuelve a aplicar todas las migraciones, así `--run` puede correr sobre la misma base.
- `--run` exige la base migrada (sirve la que deja `--migrate` o `tests/MySqlPurchase --prepare`; si falta el rol `Vendedor`, lo crea). Crea y borra un trigger sobre `auditoria_administrativa` para forzar fallas, así que la cuenta necesita ese permiso. Las filas se conservan.

**Ejecutada el 2026-12-26** sobre instancias descartables de MySQL 26.7.0 en loopback:3306: `--migrate` 8/8 PASS y `--run` 88/88 PASS. En la misma jornada, `tests/MySqlAdministration --run` dio 125 PASS (sobre la base ya usada por `--run`, que tiene todos los roles), `tests/MySqlPurchase --run` 594 PASS y `tests/MySqlAbonos --run` 126 PASS. Con la venta en mostrador (FIN-045-02), la secuencia `--migrate` y `--run` desde una base vacía dio 9/9 y 94/94 PASS.

## Pantallas Web de abonos (MVP-006, T3)

Rutas de Blazor: `/admin/abonos` (lista, renovar, suspender y reactivar), `/admin/abonos/asignar` (asignar) y `/pasajero/abonos` («Mis abonos» con el QR). Consumen los endpoints de [Abonos (MVP-006)](../reference/api.md#abonos-mvp-006-corte-api-de-asignación-y-consulta); el diseño sale de `design/fin-010-03` (W10–W16).

**Verificación automática:** `dotnet run --project tests/WebAbonos/WebAbonos.csproj` (rutas, métodos y cuerpos del cliente, rol usado por cada llamada, una escritura sin respuesta confirmada, `5xx` o con cuerpo ilegible queda «incierta» y nunca se muestra como éxito, mes en hora de Uruguay, validación de los formularios y el QR: la matriz se vuelve a leer con un lector aparte, con máscara, BCH del formato y síndrome Reed-Solomon). Además se comparó, fuera del repositorio, la matriz con la librería `qrcode` (en modo byte, misma versión y máscara) para ocho códigos de 64 hexadecimales: 0 módulos distintos. No se escaneó con una cámara y las pantallas Razor no tienen pruebas automatizadas de renderizado.

**Recorrido manual (camino feliz).** Con la API local y los datos de demostración:

1. Ingresar como administrador → «Abonos» → escribir `pasajero.demo@example.test` → «Buscar abonos»: se ve el conjunto sembrado (dos abonos, saldo y estado).
2. «Asignar abonos» → pasajero, origen, destino, mes y unidades → «Ver itinerarios» → elegir una opción: la vista previa lista un abono por tramo → «Confirmar asignación»: el aviso verde sale de la respuesta de la API. Repetir el mismo itinerario y mes: aparece el error de duplicado con «Ir a Renovar».
3. En la lista: «Suspender conjunto» → confirmar: los estados cambian solo cuando responde la API. «Renovar conjunto» queda deshabilitado mientras esté suspendido; «Reactivar conjunto» lo habilita. «Renovar conjunto» → mes y unidades → «Confirmar renovación» (el saldo sobrante se pierde, como avisa la pantalla).
4. Salir e ingresar como `pasajero.demo@example.test` → «Mis abonos»: una tarjeta por abono con vigencia, saldo y estado; «Mostrar QR de este abono» solo en abonos activos; en los demás se ve el motivo. En el detalle, «Actualizar saldo» vuelve a pedir los datos a la API.
5. Fallos: detener la API y pulsar «Actualizar» o «Confirmar asignación»: se muestra el error con «Reintentar» y, en las escrituras, «No sabemos si los abonos se crearon» sin ningún cambio de saldo.

### Venta por intervalo sobre salidas generadas (FIN-017 T7 / FIN-003)

- **Sin base de datos:** `dotnet run --project tests/PurchaseHolds/PurchaseHolds.csproj --no-launch-profile` incorpora `IntervalSalesChecks`. Genera con el generador real una salida de Nueva Palmira–Colonia (4 paradas, 6 servicios por par) y compra con `ItinerariosService` e `IntentosCompraService` reales. **Código real:** predicados `OcupacionAsientosCompra`/`IntervalsOverlap` (comparados contra la regla de tramos compartidos para todos los pares de 1 a 6), índices únicos del modelo EF, `PoliticaConfirmacionCompra` y `EmisionCompra`. **Fake:** `TransactionContractRepository` (reimplementa bajo un semáforo la lógica de `IntentosCompraRepository`/`ConfirmacionesCompraRepository`); no ejecuta `SELECT ... FOR UPDATE`. Cada check se rotula `REAL`, `FAKE` o `STATIC SOURCE`. Las pruebas de concurrencia del fake solo prueban la serialización por salida; la carrera real contra MySQL la cubre `tests/MySqlPurchase` (FIN-003), que no se ejecutó en este puerto.

## Comprobaciones SQL posteriores de solo lectura

Ejecuta estas consultas únicamente con autorización de lectura al fixture y reemplaza `<IC>` y `<PG>` por identificadores observados. No selecciones ni copies `qr_opaco`; informa solo cantidades/identificadores de ticket. La suite ya se ejecutó; estas consultas son una comprobación posterior opcional, no autorizan cambios ni una nueva corrida. Las cantidades de una DB con datos retenidos no son un nuevo resultado limpio de suite.

```sql
SELECT ic.intento_id, ic.usuario_id, ic.hold_vence_utc,
       p.pago_id, p.estado, p.importe_esperado, p.importe_pagado, p.moneda,
       p.orden_proveedor_id, p.clave_devolucion,
       COUNT(DISTINCT c.compra_id) AS compras,
       COUNT(DISTINCT cs.compra_servicio_id) AS tramos_compra,
       COUNT(DISTINCT t.ticket_id) AS tickets,
       COUNT(DISTINCT t.qr_opaco) AS qr_distintos
FROM intento_compra ic
LEFT JOIN pago p ON p.intento_id = ic.intento_id
LEFT JOIN compra c ON c.intento_id = ic.intento_id AND c.pago_id = p.pago_id
LEFT JOIN compra_servicio cs ON cs.compra_id = c.compra_id
LEFT JOIN ticket t ON t.compra_servicio_id = cs.compra_servicio_id
WHERE ic.intento_id = '<IC>' AND p.pago_id = '<PG>'
GROUP BY ic.intento_id, ic.usuario_id, ic.hold_vence_utc, p.pago_id,
         p.estado, p.importe_esperado, p.importe_pagado, p.moneda,
         p.orden_proveedor_id, p.clave_devolucion;
```

La correlación se comprueba por intento **y pago**: un pago rechazado no debe heredar los tickets de otro pago aprobado del mismo intento. Una regresión de la consulta extraída de esta guía, con SQLite en memoria, falló antes del ajuste y pasó después: rechazado `0/0/0/0`, aprobado `1/2/2/2` (compras/tramos/tickets/QR distintos). Esto no acredita compatibilidad ni ejecución en MySQL.

```sql
SELECT ti.orden, ti.servicio_id, ti.tramo_id, ti.importe,
       ti.politica_asiento, ti.numero_asiento,
       t.ticket_id, (t.qr_opaco IS NOT NULL) AS qr_presente
FROM tramo_intento_compra ti
LEFT JOIN compra_servicio cs ON cs.intento_id = ti.intento_id AND cs.orden = ti.orden
LEFT JOIN ticket t ON t.compra_servicio_id = cs.compra_servicio_id
WHERE ti.intento_id = '<IC>'
ORDER BY ti.orden;
```

Para revisar solapamientos confirmados, el conteo debe ser cero cuando se comparen tickets de compras distintas con la misma salida y asiento, usando el intervalo estricto `a.orden_embarque < b.orden_desembarque AND b.orden_embarque < a.orden_desembarque`. No filtres tickets ya confirmados según el vencimiento del hold: la ocupación confirmada no desaparece al vencerlo. La suite MySQL observó la protección de asientos confirmados incluso tras vencer el hold; esta consulta opcional de solo lectura no se ejecutó.

## Checkout Pro TEST y clientes (entorno aislado `PurchaseTests`)

Es un recorrido separado de la suite MySQL. Además de `ConnectionStrings__Berruti`, configura la credencial `MercadoPago__AccessToken`, la confirmación humana `MercadoPago__TestCredentialOriginConfirmed=true` y los valores esperados `MercadoPago__ExpectedSellerId`/`MercadoPago__ExpectedSiteId`, previamente verificados en el panel de TEST. Las cuatro claves `MercadoPago__*` pueden ir en el mismo `.env` privado de la API (preferido; `scripts/start-api-local.ps1` las acepta como opcionales, una vez cada una, sin comillas, y no imprime sus valores) o como variables `$env:` de la terminal; si una clave falta en el `.env`, se conserva la variable de terminal. `scripts/reset-local-db.ps1` las ignora. La API valida cada operación con el endpoint de identidad; un prefijo del token no acredita TEST. No uses el token disponible cuyo origen no está confirmado. Para la pareja aislada, configura `Api__BaseUrl` del Web como `https://localhost:7053` y arranca sin el perfil Development usando el listener HTTPS existente:

```powershell
$env:ASPNETCORE_ENVIRONMENT = 'PurchaseTests'
dotnet run --no-restore --project src/Api/API-Berruti/API-Berruti/API-Berruti.csproj --no-launch-profile -- --urls https://localhost:7053
```

El puerto HTTPS proviene del perfil existente; este comando futuro no fue ejecutado y el listener/certificado TLS requiere verificación manual tras autorización. El arranque normal no migra ni siembra. Nunca uses estas claves en `EXPO_PUBLIC_*`; no guardes tarjeta/CVV, tokens, credenciales ni QR en logs o capturas. No se validó una URL de retorno común ni deep link: después de cerrar el checkout, vuelve manualmente a la misma pestaña Web o a la app Mobile y pulsa **Verificar pago** para sincronizar el mismo intento. El retorno del navegador no confirma la compra.

En cada cliente, busca el itinerario de dos tramos, acepta explícitamente la cotización vigente, abre solo la URL HTTPS devuelta por la API y luego sincroniza el mismo intento. No crees otro intento/pago para resolver un resultado pendiente o desconocido. Confirma que el estado proviene de una respuesta autoritativa de la API, que la aprobación emite una compra con dos tickets distintos y el asiento esperado, y que rechazo/desconocido no emite tickets. Para aprobación tardía, confirma `DevolucionPendiente` y ausencia de compra/tickets; una solicitud de devolución no demuestra que el proveedor la completó.

El entorno TEST se comunica con el proveedor y persiste cambios: usá solo cuentas y medios de pago de prueba del proveedor. La confirmación/visualización de QR, wallet y escaneo quedan en MVP-005.

## Referencias

- [API implementada](../reference/api.md#intentos-de-compra-corte-http)
- [Configuración de clientes y credenciales](client-api-configuration.md)
- [Reinicio local destructivo](local-database-reset.md)
