# Resolver problemas del arranque local

Aplicá solo el caso que coincida con tu error. Para el camino normal seguí el [tutorial](../tutorials/first-local-run.md); para puertos y alcance de red consultá [cliente/API](client-api-configuration.md).

## Windows: Expo pide ngrok aunque está instalado globalmente

**Síntoma observado:** al iniciar el túnel apareció `CommandError: Install @expo/ngrok@^4.1.0 and try again.`

En esta sesión Windows, el paquete global `@expo/ngrok@4.1.3` podía cargarse, pero el resolver exacto de Expo daba `MODULE_NOT_FOUND`. La consulta del prefijo global mediante `npm.cmd` fallaba con `spawn EINVAL` y omitía la raíz global real. Es evidencia de este entorno (Node `24.11.1`, npm `11.19.0`, Expo `57.0.27`), **no un diagnóstico universal de cualquier error ngrok** ni evidencia de incompatibilidad de todas esas versiones.

Si el paquete global ya está disponible y coincide el problema de resolución, este workaround **temporal fue verificado en la sesión**. En PowerShell, desde la raíz:

```powershell
cd src/Mobile
$previousNodePath = $env:NODE_PATH
try {
    $env:NODE_PATH = (npm root -g).Trim()
    npx expo start --tunnel
} finally {
    $env:NODE_PATH = $previousNodePath
}
```

Esperá el QR del túnel, conectá el cliente Expo compatible y al terminar presioná Ctrl+C; al salir del bloque se restaura el valor anterior de `NODE_PATH`. No modifica settings permanentes ni archivos del proyecto. Si `npm root -g` falla o falta el paquete, este caso no queda resuelto por el workaround: conservá el error para diagnosticarlo con el equipo, sin reinstalaciones especulativas.

El usuario escaneó el QR y reportó «perfecto, anda». Eso acredita un **arranque en dispositivo reportado por la persona**, no una observación del agente en celular, una revisión visual de insets ni integración con la API. Los intentos independientes anteriores de Metro que agotaron el tiempo siguen siendo historia válida; ver [informe §7](../project-report.md#7-calidad-pruebas-y-gestión-de-configuración).

## .NET: SDK o solución no reconocidos

Comprobá `dotnet --list-sdks` y que exista un SDK .NET 10 compatible con `net10.0` y `.slnx`. Ejecutá desde las rutas del [tutorial](../tutorials/first-local-run.md); `API-Berruti` y `Web-App` no son proyectos en la raíz. No cambies frameworks ni recrees soluciones para ocultar un error de entorno.

## .NET: advertencia de redirección HTTPS en arranque HTTP

`Failed to determine the https port for redirect` se observó en la verificación HTTP con overrides y sin perfil de lanzamiento. Ambos `Program.cs` conservan redirección HTTPS. En esa ejecución, las respuestas HTTP comprobadas igualmente fueron 200; eso no prueba TLS. Revisá el perfil y las URLs de escucha con [cliente/API](client-api-configuration.md), sin eliminar middleware ni confiar certificados como solución automática. El perfil HTTPS y sus certificados requieren una comprobación aparte.

## Mobile: auditoría o Metro sin confirmación

La auditoría histórica pendiente registró 22 paquetes afectados (15 altos, 7 moderados), con tres avisos distintos, descritos en el [informe §7](../project-report.md#7-calidad-pruebas-y-gestión-de-configuración); no es una auditoría nueva. No se aplicó `npm audit fix`; un aviso no demuestra por sí solo explotabilidad ni explica el timeout histórico de Metro. Conservá logs, entorno y resultado observado; no declares readiness por logs sin verificar conexión. Detené solo los servidores que iniciaste y evitá cambios de paquetes o settings hasta tener un diagnóstico acotado.

## API: una escritura queda sin respuesta cuando otra sesión retiene filas

Causa: MySQL espera 50 s un bloqueo de fila (`innodb_lock_wait_timeout`) y el comando del cliente vence a los 5 s (`DefaultCommandTimeout`); cuando vence primero, MySql.Data nunca completa la tarea y el pedido queda colgado. Desde FIN-012, [`EsperaBloqueoInterceptor`](../../src/Api/API-Berruti/API-Berruti/Data/EsperaBloqueoInterceptor.cs) ejecuta `SET SESSION innodb_lock_wait_timeout = 3` al abrir cada conexión del `BerrutiDbContext`, y las escrituras operativas y la generación de Servicios responden `409` a los ~3 s sin cambiar datos. Si ves un pedido colgado, buscá una sesión MySQL con transacción abierta (`SHOW PROCESSLIST` o reiniciá esa sesión). El valor global del servidor no se modifica.

## Web: «El asistente no está disponible en este momento»

El panel del asistente (FIN-022) muestra ese mensaje cuando la API responde `502`, no se la puede contactar o la solicitud vence. Es el comportamiento previsto cuando la API no puede consultar a OpenRouter; «Buscar itinerario» sigue funcionando. Causas habituales, a verificar en los logs de la API (la Web no recibe el detalle a propósito):

- **Falta la clave:** agregá `OpenRouter__ApiKey=<clave>` (sin comillas) al `.env` privado de la API (`src/Api/API-Berruti/API-Berruti/.env`, que `scripts/start-api-local.ps1` acepta junto con `OpenRouter__Modelo` y `OpenRouter__TimeoutSegundos`), o usá user-secrets o la variable de entorno, y reiniciá la API. La API solo acepta modelos gratuitos (`:free` u `openrouter/free`); no cargues créditos en la cuenta. El nombre es exactamente `OpenRouter__ApiKey` (doble guion bajo): con otro nombre el script rechaza el archivo. Sin clave, la API arranca y el asistente responde `502`.
- **Cuota agotada (429):** los modelos gratuitos tienen un límite diario (50 solicitudes por día y 20 por minuto sin créditos); esperá a que se renueve.
- **Tiempo de espera:** los modelos gratuitos pueden tardar; la API corta a los `OpenRouter:TimeoutSegundos` (40 por defecto) y responde `502`, antes de que venzan los 45 s que espera el chat de la Web. Si subís ese valor por encima de 45, la Web muestra «no disponible» aunque la API siga esperando. `openrouter/free` elige modelos al azar que suelen razonar y tardar más: por eso el valor por defecto es un modelo gratuito fijo y rápido (`nvidia/nemotron-3.5-lightning:free`), con alternativas gratuitas si ese modelo responde 429.

«Tu sesión venció, ingresá de nuevo» indica un `401`: volvé a ingresar. Sin sesión, el panel solo pide ingresar.

## API: «Ombúes» se ve como «OmbÃºes» al consultar desde PowerShell

No es un problema de la base ni de la API (FIN-031). La API responde `Content-Type: application/json; charset=utf-8` y los bytes de «Ombúes» son UTF-8 correctos (`4f6d62c3ba6573`). La corrupción aparece cuando Windows PowerShell 5.1 recibe la salida de `curl.exe` por una tubería: decodifica esos bytes con la página de códigos de la consola (por ejemplo, Windows-1252 o IBM850), no como UTF-8. El resultado es «OmbÃºes» o «Omb├║es», según la página de códigos.

Para comprobar el dato real:

- Usá `Invoke-RestMethod <url>/api/paradas`, que respeta el `charset` de la respuesta, o guardá la salida con `curl.exe -o archivo.json` y abrila como UTF-8.
- Verificá los bytes en lugar del texto de la consola, por ejemplo con Node: `Buffer.from(nombre).toString('hex')`.

Verificado en Railway el 2026-12-12. `GET /api/paradas` devolvió las 11 paradas con «Ombúes» correcto. Además, una parada de prueba creada y editada con «Ñandú», «Ómnibus» y «é» se leyó con los mismos bytes y después se eliminó.
