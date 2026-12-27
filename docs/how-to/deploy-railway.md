# Desplegar API, MySQL y Web en Railway

Guía para desplegar la API y una base MySQL administrada en [Railway](https://railway.com). La API/MySQL corresponden a FIN-024; la Web a FIN-027 (sección 7). Mobile solo apunta a la URL pública por configuración. Es una demostración académica: **datos ficticios, pagos Mercado Pago solo en TEST, ninguna credencial real**.

**Decidido (Diego, 2026-12-06):** plataforma Railway; en Producción la API acepta cualquier host/puerto/base si el usuario no es `root` y tiene contraseña; confía en `X-Forwarded-Proto`/`X-Forwarded-For` del proxy; y un comando de pre-deploy migra y siembra sin borrar nada.

## Estado

| Ítem | Estado |
| --- | --- |
| Código: validación de conexión en Production, encabezados del proxy, `--inicializar-despliegue`, `Dockerfile`, `railway.json` | Implementado en la rama `feature/fin-024-deploy-railway`; cubierto por pruebas unitarias (ver el PR para el resultado ejecutado). |
| Build de la imagen Docker | Verificado en Railway (2026-12-06). |
| Despliegue real en Railway, migración y seed remotos | Verificado (2026-12-06, commit `7d5b984`): pre-deploy migró y sembró la demo; la API responde por HTTPS (catálogo 200; ingreso con clave incorrecta 401, no 400; HTTP plano redirige 301 a HTTPS). |
| Recorrido Web contra la URL pública | Verificado en Web (2026-12-06, Web local con `Api__BaseUrl` apuntando a Railway): ingreso del pasajero demo, búsqueda Ombúes → Colonia, compra TEST aprobada (compra CO-1, tickets TI-1 y TI-2) y «Mis compras» con QR. **Pendiente:** recorrido en Mobile. |
| Plan de Railway | **Free** (decisión de Diego, 2026-12-06; falta la confirmación de Enzo en el PR). Límites en la sección siguiente. |

## Capa gratuita: límites

Según la [documentación de Railway](https://docs.railway.com/pricing/free-plan), consultada el 2026-12-06 (puede cambiar):

- USD 0 por mes, sin tarjeta, con USD 5 de uso mensual que no se acumulan. Las cuentas nuevas empiezan con 30 días de prueba.
- 1 proyecto con hasta 3 servicios (acá: API y MySQL), cada uno con hasta 1 vCPU y 0,5 GB de RAM; 1 volumen de 0,5 GB; dominio `*.up.railway.app`; sin dominio propio ni elección de región.
- Los servicios **se duermen** tras 5 a 10 minutos sin tráfico saliente y despiertan con el siguiente pedido: el primer pedido después de una pausa tarda más.
- Si se agota el crédito, los servicios se detienen hasta el ciclo siguiente; los datos del volumen se conservan.

Observado en el primer deploy:

- La plantilla de MySQL arranca con `--innodb-buffer-pool-size=1G`, más que la RAM del plan. Se bajó a `128M` en el *Start Command* del servicio MySQL (*Settings → Deploy*).
- MySQL se duerme tras unos minutos sin uso y tarda 5 a 7 s en despertar. El pre-deploy reintenta la conexión cada 5 s hasta 2 minutos. En Production la API espera a MySQL (hasta 8 sondeos de 1 s) si no lo usó en los últimos 30 s. Medido el 2026-12-06 con MySQL dormido: el catálogo respondió 200 en 12,7 s (incluye despertar la API y MySQL). Por eso Mobile espera hasta 20 s por pedido (antes 12 s); la Web espera 15 s.
- El pago TEST exige pagar con un **comprador de prueba** de Mercado Pago («Ingresar con mi cuenta»); con tarjeta como invitado Mercado Pago responde «Una de las partes con la que intentas hacer el pago es de prueba.».
- «Verificar pago» consulta a Mercado Pago y puede tardar más de 10 s; tras un arranque en frío la primera verificación puede mostrar «No se pudo confirmar el resultado». Volver a verificar el mismo intento lo resuelve y no crea otro pago.
- Pendiente: comprobar que el crédito mensual alcance.

## 1. Desplegar

1. En Railway, creá un proyecto nuevo y agregá el servicio **MySQL** (plantilla de base de datos).
2. Agregá un servicio desde el repositorio de GitHub. Conectalo desde el dashboard (*Settings → Source → Connect Repo*): si se configura solo por CLI, Railway no recibe los pushes y hay que desplegar con `railway redeploy --service api --from-source`. La configuración también puede fijarse en el servicio (*Settings*: builder Dockerfile, *Pre-deploy Command*), que fue lo que se usó en el primer deploy. En *Settings → Source → Root Directory* ingresá `src/Api/API-Berruti`, y en *Settings → Config-as-code → Railway Config File* ingresá la ruta absoluta `/src/Api/API-Berruti/railway.json`: el archivo de configuración no sigue al Root Directory. Railway construye con el [`Dockerfile`](../../src/Api/API-Berruti/Dockerfile) y toma el pre-deploy de [`railway.json`](../../src/Api/API-Berruti/railway.json). Comprobá en el log del primer deploy que aparezca «Inicialización del despliegue: migraciones aplicadas».
3. Creá el usuario de la aplicación en MySQL (sección 2) y cargá las variables (sección 3).
4. En *Settings → Networking* del servicio de la API, generá un dominio público. Railway termina HTTPS y reenvía HTTP al contenedor, que escucha en `PORT`.
5. Desplegá. Antes de iniciar cada versión, Railway ejecuta `dotnet API-Berruti.dll --inicializar-despliegue`: exige `DemoSeed__Contrasena`, aplica las migraciones pendientes y siembra la demo **solo si no hay usuarios**. Nunca borra tablas. Si la configuración es inválida termina con código 2 y el deploy falla. `--reset-local` se rechaza en Production.
6. La siembra no es una sola transacción. Si falla a mitad, el deploy falla con un mensaje que pide recrear la base (sección 4); los deploys siguientes también fallan mientras la base esté a medio sembrar.

## 2. Usuario propio de la aplicación (no root)

En Production la API rechaza `root`. Abrí la consola del servicio MySQL (o `railway connect MySQL`) con la cuenta administradora de Railway y ejecutá, con tu propia contraseña (generada, larga, sin comillas simples) y el nombre de base real (`MYSQLDATABASE`, por defecto `railway`):

```sql
CREATE USER 'berruti_app'@'%' IDENTIFIED BY '<contraseña-generada>';
GRANT SELECT, INSERT, UPDATE, DELETE, CREATE, ALTER, DROP, INDEX, REFERENCES
  ON `railway`.* TO 'berruti_app'@'%';
```

Los privilegios de esquema (`CREATE`, `ALTER`, `DROP`, `INDEX`, `REFERENCES`) los necesita la migración de EF Core; el alcance se limita a la base de la aplicación, sin `GRANT OPTION` ni acceso a otras bases. No pegues la contraseña en el chat, el PR ni archivos versionados.

## 3. Variables de la plataforma

Se cargan en el servicio de la API (*Variables*). **Nunca se versionan.**

| Variable | Valor |
| --- | --- |
| `ConnectionStrings__Berruti` | `Server=${{MySQL.MYSQLHOST}};Port=${{MySQL.MYSQLPORT}};Database=${{MySQL.MYSQLDATABASE}};User ID=berruti_app;Password=<contraseña-del-usuario-app>;` |
| `Jwt__Key` | Aleatoria, **≥ 32 bytes**. Generala con `openssl rand -base64 48` o, en PowerShell, `[Convert]::ToBase64String((1..48 \| ForEach-Object { Get-Random -Maximum 256 }))`. |
| `DemoSeed__Contrasena` | Contraseña de prueba desechable para las cuentas demo (obligatoria para el pre-deploy). |
| `MercadoPago__AccessToken` | Token **TEST**. Las cuatro variables `MercadoPago__*` son necesarias para la compra y para la consulta de compra pendiente que hace «Buscar viaje» con sesión iniciada; sin ellas esa consulta responde 500. |
| `MercadoPago__ExpectedSellerId` | Id de usuario del dueño del token TEST. |
| `MercadoPago__ExpectedSiteId` | Sitio esperado (`MLU`). |
| `MercadoPago__TestCredentialOriginConfirmed` | `true` solo si confirmaste en el panel que la credencial es TEST ([detalle](purchase-test-checks.md)). |
| `OpenRouter__ApiKey` | Clave de OpenRouter para el asistente de IA (FIN-022). Opcional: sin ella la API arranca y el asistente responde 502. Opcionales: `OpenRouter__Modelo` (por defecto `nvidia/nemotron-3.5-lightning:free`, con alternativas gratuitas ante un 429; solo modelos gratuitos) y `OpenRouter__TimeoutSegundos` (por defecto 40, por debajo de los 45 s del chat de la Web). |
| `Correos__UrlWeb` | URL pública HTTPS de la Web, sin ruta, para el enlace a «Mis compras» de los correos simulados (FIN-043). Opcional: sin ella la API funciona y el enlace apunta a `https://localhost:7054`. Un valor inválido (por ejemplo, sin `https://`) detiene la API y `--inicializar-despliegue`. |

Notas:

- Host, puerto y base se toman de la red privada con la sintaxis de referencia `${{MySQL.MYSQLHOST}}` (ajustá `MySQL` al nombre real del servicio). **No** uses `MYSQLUSER`/`MYSQLPASSWORD`: son de `root`, y la API los rechaza. Usuario y contraseña son los de la sección 2.
- Si la contraseña tiene `;` o `=`, la cadena de conexión se rompe: generala alfanumérica.
- En Production los tiempos son 15 s de conexión y 30 s por comando; el pre-deploy usa 300 s por comando.
- `ASPNETCORE_ENVIRONMENT=Production` ya lo fija el `Dockerfile`.

### Migración `IndicesClavesForaneas` interrumpida

MySQL no revierte el DDL. Si el pre-deploy se corta después de que la migración cambió las dos tablas y antes de anotarla en el historial, todos los deploys siguientes fallan con `Duplicate key name 'IX_asignacion_abonos_pasajero_id'`. No hace falta recrear la base. En la consola de MySQL, sobre la base de la aplicación:

1. Confirmá que existen los dos índices nuevos:

   ```sql
   SHOW INDEX FROM `asignacion_abonos` WHERE Key_name IN ('IX_asignacion_abonos_pasajero_id', 'uq_asignacion_abonos_vigente');
   SHOW INDEX FROM `intento_compra` WHERE Key_name = 'uq_intento_compra_usuario_clave';
   ```

   Tienen que aparecer `IX_asignacion_abonos_pasajero_id`, `uq_asignacion_abonos_vigente` empezando por `clave_itinerario` y `uq_intento_compra_usuario_clave` empezando por `clave_creacion`.
2. Solo si se cumplen los tres, anotá la migración y redesplegá:

   ```sql
   INSERT INTO `__EFMigrationsHistory` (`MigrationId`, `ProductVersion`)
   VALUES ('20261226232715_IndicesClavesForaneas', '10.0.11');
   ```

Si se cortó antes (falta `IX_asignacion_abonos_pasajero_id`), no hagas nada a mano: redesplegá, la migración se vuelve a aplicar sola.

### Migración `LugaresParados` interrumpida

Son tres `ALTER TABLE`, uno por tabla (`vehiculo`, `intento_compra`, `tramo_intento_compra`); cada uno se aplica entero o no se aplica. Si el pre-deploy se corta después del primero y antes de anotar la migración, los deploys siguientes fallan con `Duplicate check constraint name 'ck_vehiculo_maximo_parados'`. No hace falta recrear la base:

1. Mirá qué columnas existen:

   ```sql
   SELECT TABLE_NAME, COLUMN_NAME FROM information_schema.COLUMNS
   WHERE TABLE_SCHEMA = DATABASE() AND COLUMN_NAME IN ('maximo_parados', 'acepta_parados', 'parado', 'limite_reservado');
   ```
2. Por cada tabla que no aparezca, ejecutá su `ALTER TABLE` tal como está en [el script](../../scripts/database/20261227024506_LugaresParados.sql).
3. Con las cuatro columnas, anotá la migración y redesplegá:

   ```sql
   INSERT INTO `__EFMigrationsHistory` (`MigrationId`, `ProductVersion`)
   VALUES ('20261227024506_LugaresParados', '10.0.11');
   ```

Revertir la migración con algún lugar parado guardado falla en el primer paso, sin borrar nada.

No subas ningún máximo de parados hasta que la instancia anterior de la API haya terminado: no cuenta los lugares parados.

Si la reversión se corta después de su primer paso, reintentarla falla con `Duplicate check constraint name 'ck_reversa_sin_parados'`. Quitá esa restricción a mano (``ALTER TABLE `tramo_intento_compra` DROP CHECK `ck_reversa_sin_parados`;``) y volvé a revertir.

## 4. Recrear la base

> **Advertencia:** borra **todos** los datos del despliegue. Es solo para la demo con datos ficticios.

El pre-deploy nunca borra nada, así que recrear es manual:

1. En la consola de MySQL: ``DROP DATABASE `railway`; CREATE DATABASE `railway`;`` y volvé a otorgar los privilegios de la sección 2. Alternativa: borrar el servicio MySQL, crear uno nuevo, repetir la sección 2 y actualizar las referencias.
2. Redesplegá la API (*Redeploy*). El pre-deploy migra la base vacía y siembra la demo.

Cualquier cuenta o dato creado desde la app se pierde.

## 5. Rotar secretos

Cambiá la variable en Railway y redesplegá.

- **`Jwt__Key`:** invalida todos los tokens vigentes; los usuarios deben ingresar de nuevo.
- **Contraseña MySQL de la app:** `ALTER USER 'berruti_app'@'%' IDENTIFIED BY '<nueva>';` en la consola de MySQL, luego actualizá `ConnectionStrings__Berruti` y redesplegá. Entre ambos pasos la API no conecta.
- **Token Mercado Pago TEST:** reemplazá `MercadoPago__AccessToken` y, si cambia la cuenta, `ExpectedSellerId`/`ExpectedSiteId`; mantené la confirmación TEST solo si el origen es de prueba.
- **`DemoSeed__Contrasena`:** solo se usa al sembrar una base vacía; cambiarla no modifica cuentas existentes (recrear la base, sección 4).

## 6. Apuntar Web y Mobile

Sin cambios de código; la URL es la raíz HTTPS del dominio público, sin ruta ([detalle](client-api-configuration.md)):

- Web: `Api__BaseUrl=https://<dominio>.up.railway.app`.
- Mobile: `EXPO_PUBLIC_API_URL=https://<dominio>.up.railway.app` y reiniciar Metro con `-c`. Para un APK instalable sin Metro, ver [APK Mobile con EAS](mobile-apk-eas.md).

## 7. Desplegar el servicio Web (FIN-027)

**Verificado (2026-12-12):** servicio `web` desde `main` en https://web-production-e68822ce.up.railway.app; recorrido Web de esta sección completo (PRs #223 y #224).

**Decidido (Diego, 2026-12-12):** la Web confía en el proxy igual que la API. En Production acepta `X-Forwarded-Proto`/`X-Forwarded-For` del proxy inmediato sin lista de IPs, porque Railway no publica IPs fijas de su proxy y el contenedor solo es alcanzable a través de él. Esto reemplaza la lista explícita fail-closed del PR #217.

- Fuera de Production se ignoran los encabezados reenviados: `/ingreso` y `/_blazor` siguen exigiendo HTTPS real.
- Solo se procesa un salto. `X-Forwarded-Host` no altera el host; los encabezados no autentican al usuario.
- El [middleware estándar de ASP.NET Core](https://learn.microsoft.com/en-us/aspnet/core/host-and-deploy/proxy-load-balancer?view=aspnetcore-10.0) restaura el esquema antes de HSTS, el límite HTTPS, la redirección, antiforgery y SignalR.

### Configuración del servicio

1. Servicio `web` en el mismo proyecto y entorno; rama `main`, *Root Directory* `src/Web/Web-App`, builder **Dockerfile** (`Dockerfile` relativo a esa raíz). No cambiar API ni MySQL.
2. Variable `Api__BaseUrl=https://<dominio-publico-api>` (raíz HTTPS pública, sin ruta/query/credenciales). `ASPNETCORE_ENVIRONMENT=Production` ya está en la imagen. No cargar DB, JWT, Mercado Pago ni OpenRouter en Web.
3. **Una réplica**: los circuitos InteractiveServer y la sesión son memoria del proceso; [Railway no ofrece sticky sessions](https://docs.railway.com/reference/scaling).
4. No sobrescribir *Start Command*: la imagen escucha HTTP en el `PORT` inyectado (8080 como fallback) con usuario no root. **Sin pre-deploy**.
5. *Healthcheck Path* `/health` y un dominio público HTTPS. `GET`/`HEAD /health` responde 200 sin redirección, autenticación, API ni DB: prueba vida del proceso, **no** disponibilidad funcional.

No crear `railway.json` para este servicio: [Config as Code está deprecado](https://docs.railway.com/config-as-code/reference) (consulta 2026-12-12). Los ajustes quedan en el dashboard.

### Recorrido manual para el PR

Con usuarios y datos ficticios, registrar URL pública, commit desplegado, fecha y resultado de cada paso (sin tokens, contraseñas ni payloads sensibles):

1. Abrir Web por HTTPS: certificado válido, assets y búsqueda contra la API.
2. En DevTools, `/_blazor/negotiate` y WebSocket `wss` con **101**; cortar/restaurar conectividad y comprobar reconexión. El modo «Offline» de DevTools puede no cerrar un WebSocket abierto: cortá la red real o recargá tras restaurarla.
3. Ingresar, buscar viaje, completar una compra **TEST** y verificar el QR en Mis compras.
4. Abrir «Ubicación del servicio» y comprobar que carguen la lista de servicios y el mapa (la Web no pide geolocalización; eso es de Mobile).
5. Tras un reinicio, comprobar recuperación; puede perderse el circuito y exigirse reingreso. Enzo confirma los criterios originales antes de cerrar FIN-027.

Comprobación local sin infraestructura: `dotnet run --no-restore --project tests/WebAuthentication/WebAuthentication.csproj`, `dotnet run --no-restore --project tests/WebPurchase/WebPurchase.csproj` y `dotnet build --no-restore src/Web/Web-App/Web-App/Web-App.csproj -c Release`. No equivalen al recorrido desplegado.

## Límites conocidos

- El build de la imagen no se verificó localmente.
- En la API y la Web, el proxy se confía solo en Production; fuera de ella se ignora `X-Forwarded-*` y sigue exigiendo HTTPS directo.
- La demo desplegada no autoriza credenciales ni usuarios reales ni cobros reales.
- Sin revocación de JWT al cerrar sesión (riesgo ya aceptado, ver [contratos de autenticación](../reference/auth-contracts.md)); solo restablecer la contraseña invalida los tokens anteriores (FIN-044).
- La recuperación de contraseña está **deshabilitada** en Railway: `POST /api/autenticacion/recuperacion` y `/restablecimiento` responden `503` `recuperacionNoDisponible` hasta tener un proveedor de correo real. **Antes de habilitar uno**, el guardado y el envío tienen que salir de la solicitud (hacerse fuera de ella): enviando dentro de la solicitud, el tiempo de respuesta revelaría si la cuenta existe. El pre-deploy aplica igualmente la migración `RecuperacionContrasena`. Comprobado solo en local; no hay verificación en Railway.
