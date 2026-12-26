---
title: Configuración de API, Web y Mobile
owner: TBD
sources:
  - src/Api/API-Berruti/API-Berruti/Program.cs
  - src/Api/API-Berruti/API-Berruti/appsettings.json
  - src/Api/API-Berruti/API-Berruti/api-local-config.example.txt
  - src/Api/API-Berruti/API-Berruti/Security/**
  - src/Api/API-Berruti/API-Berruti/Services/**/Parametros*.cs
  - src/Api/API-Berruti/API-Berruti/Data/*.cs
  - src/Web/Web-App/Web-App/Program.cs
  - src/Web/Web-App/Web-App/appsettings*.json
  - src/Mobile/app.json
  - src/Mobile/eas.json
verified: 6422ca7
status: current
---

# Configuración

Qué lee cada aplicación, con qué valores arranca y dónde se define. Los pasos están en [cliente/API](../how-to/client-api-configuration.md), el [primer arranque local](../tutorials/first-local-run.md) y el [despliegue en Railway](../how-to/deploy-railway.md).

En variables de entorno, `:` se escribe `__` (`Jwt:Key` → `Jwt__Key`). Esta página no contiene valores secretos.

## Dónde se define

| Origen | Quién lo lee |
|---|---|
| `appsettings.json` y `appsettings.<entorno>.json` | API y Web |
| Variables de entorno | API y Web (pisan a `appsettings`) |
| `src/Api/API-Berruti/API-Berruti/.env` (privado, plantilla [`api-local-config.example.txt`](../../src/Api/API-Berruti/API-Berruti/api-local-config.example.txt)) | No lo lee la API: `scripts/start-api-local.ps1` y `scripts/reset-local-db.ps1` lo convierten en variables del proceso |
| Variables de Railway | API y Web desplegadas |
| Variables de entorno de Expo / EAS | Mobile, al construir el bundle |

El `csproj` de la API no declara `UserSecretsId`; los comentarios de `Program.cs` y `ParametrosOpenRouter.cs` hablan de user-secrets (ver [Hallazgos](#hallazgos)).

## API

### Base de datos, sesión y compra

| Clave | Predeterminado | Validación | Efecto | Secreto | Dónde se define |
|---|---|---|---|---|---|
| `ConnectionStrings:Berruti` | — | [Ver reglas por entorno](#cadena-de-conexión). Se valida al crear el `DbContext`, no al arrancar | Base MySQL de la API | Sí | `.env` local; Railway |
| `Jwt:Key` | — | Al menos 32 bytes UTF-8. Si falta o es corta, el arranque normal termina con código 2 | Firma y valida los JWT (HS256) | Sí | `.env` local; Railway |
| `Jwt:Issuer` | `berruti-api` | No vacío; mismo control de arranque | Emisor del JWT | No | `appsettings.json` |
| `Jwt:Audience` | `berruti-clientes` | No vacío; mismo control de arranque | Audiencia del JWT | No | `appsettings.json` |
| `Compra:HoldMinutos` | `15` (en `appsettings.json`; sin valor en código) | Entero positivo; si no, falla el arranque | Duración del hold de asientos de un intento | No | `appsettings.json` |

La vigencia del token (7 días) es la constante `ConfiguracionJwt.Vigencia`; no se configura. El mecanismo está en [contratos de autenticación](auth-contracts.md).

#### Cadena de conexión

`ConfiguracionAutenticacion.ValidarConexion` rechaza cualquier combinación fuera de esta tabla:

| `ASPNETCORE_ENVIRONMENT` | Servidor y puerto | Base y usuario | Tiempos (conexión / comando) |
|---|---|---|---|
| `Development` | `localhost`, `127.0.0.1` o `::1`, puerto 3306 | `berrutilocal` / `berruti_app`, con contraseña | 3 s / 5 s |
| `AuthenticationTests` | Igual | `berrutiauthtests` / `berruti_test` | 3 s / 5 s |
| `PurchaseTests` | Igual | `berruticomprastests` / `berruti_purchase_test` | 3 s / 5 s |
| `Production` | Cualquiera | Usuario distinto de `root`, con contraseña | 15 s / 30 s |

Además fuerza `PersistSecurityInfo=false` y `AllowLoadLocalInfile=false`; `EsperaBloqueoInterceptor` fija `innodb_lock_wait_timeout = 3` en cada conexión de EF.

### Ubicación (`Ubicacion`, `ParametrosUbicacion`)

Valores académicos ficticios según el propio `appsettings.json`. Ninguno es secreto; un valor inválido detiene el arranque.

| Clave | Valor en `appsettings.json` | Validación | Efecto |
|---|---|---|---|
| `Ubicacion:PeriodicidadSegundos` | `30` | Entero ≥ 1 | Intervalo esperado entre posiciones del cobrador |
| `Ubicacion:MargenPeriodicidadSegundos` | `10` | Entero ≥ 0 | Margen para `cumplePeriodicidad` |
| `Ubicacion:UmbralDesactualizacionSegundos` | `120` | Entero ≥ 1 | Antigüedad a partir de la cual una posición se considera desactualizada |
| `Ubicacion:VelocidadPromedioKmH` | `60` | 1 a 200 | Llegada estimada |
| `Ubicacion:ToleranciaDemoraMinutos` | `5` | Entero ≥ 0 | Tolerancia de demora |
| `Ubicacion:ZonaHoraria` | `America/Montevideo` | Obligatoria y reconocida por el sistema | Fecha local de servicios |
| `Ubicacion:Destinos:<parada>:Latitud` / `Longitud` | Diez paradas | -90 a 90 / -180 a 180 | Coordenadas de destino para la llegada estimada |
| `Ubicacion:Comentario` | Texto | No se lee | Nota dentro del archivo |

### Asistente (`OpenRouter`, `ParametrosOpenRouter`)

| Clave | Predeterminado | Validación | Efecto | Secreto |
|---|---|---|---|---|
| `OpenRouter:ApiKey` | — (opcional) | Solo se exige al consultar; sin ella `POST /api/asistente/enviar` responde 502 | Clave del proveedor | Sí |
| `OpenRouter:Modelo` | `nvidia/nemotron-3.5-lightning:free` | `openrouter/free` o terminado en `:free`; si no, falla el arranque | Modelo usado | No |
| `OpenRouter:BaseUrl` | `https://openrouter.ai/api/v1/` | HTTPS; HTTP solo en loopback | Raíz del proveedor | No |
| `OpenRouter:TimeoutSegundos` | `40` | Mayor que 0 y hasta 300 | Espera máxima al proveedor | No |

Los modelos alternativos son fijos en código (`AlternativosPorDefecto`). `scripts/start-api-local.ps1` no admite `OpenRouter__BaseUrl` en `.env`.

### Mercado Pago (`MercadoPago`, `ParametrosMercadoPago`)

Las cuatro claves se validan juntas, recién cuando se crea un servicio que usa el proveedor (inicio y consulta de pago, sincronización, cancelación e intento pendiente). Si falta una, el pedido falla con 500; ver [errores](errors.md#errores-no-previstos-500).

| Clave | Validación | Secreto |
|---|---|---|
| `MercadoPago:AccessToken` | No vacío | Sí |
| `MercadoPago:ExpectedSellerId` | Entero positivo | No |
| `MercadoPago:ExpectedSiteId` | No vacío | No |
| `MercadoPago:TestCredentialOriginConfirmed` | Debe ser `true` | No |

Todas sin predeterminado; se definen en `.env` local o Railway ([cómo obtenerlas](../how-to/purchase-test-checks.md)).

### Semilla, alojamiento y registro

| Clave | Predeterminado | Efecto | Secreto |
|---|---|---|---|
| `DemoSeed:Contrasena` | — | Contraseña de las cuentas demo: obligatoria (1 a 255) para `--reset-local` en `Development` y para `--inicializar-despliegue` | Sí |
| `ASPNETCORE_ENVIRONMENT` | `Development` en `launchSettings.json`; `Production` en el `Dockerfile` | Reglas de conexión, OpenAPI (solo `Development`), proxy y espera de base (solo `Production`) | No |
| `PORT` | `8080` | El `Dockerfile` la pasa a `ASPNETCORE_HTTP_PORTS` | No |
| `AllowedHosts` | `*` | Filtro de host de ASP.NET Core | No |
| `Logging:LogLevel:*` | `Information`; `Microsoft.AspNetCore`: `Warning` | Nivel de registro. `Program.cs` silencia `Microsoft.EntityFrameworkCore` | No |

Puertos locales (`Properties/launchSettings.json`): perfil `http` en `http://localhost:5095`; `https` en `https://localhost:7053` y `http://localhost:5095`.

### Argumentos de línea de comandos

Cada uno ejecuta una tarea y termina sin atender pedidos (`Program.cs`).

| Argumento | Restricción | Efecto |
|---|---|---|
| `--reset-local` | Rechazado en `Production` | Borra las tablas y migra; siembra la demo solo en `Development` ([guía](../how-to/local-database-reset.md)) |
| `--inicializar-despliegue` | Solo `Production`; lo ejecuta `railway.json` antes de cada deploy | Migra y siembra si la base está vacía |
| `--sembrar-demo-2027` | Solo fuera de `Production`, como primer argumento | Siembra aditiva de 2027 ([guía](../how-to/fin-028-demo-2027.md)) |
| `--sembrar-demo-2027-confirmado` | Solo `Production`, como primer argumento | Igual |
| `--hasta=yyyy-MM` | Opcional, con los dos anteriores; mes de 2027 | Limita la generación |

`dotnet ef` usa `BerrutiDbContextFactory`: lee `ASPNETCORE_ENVIRONMENT` (predeterminado `Development`) y `ConnectionStrings__Berruti`; sin ella usa una cadena de relleno definida en el código, suficiente para `migrations add` y `migrations script`.

## Web

| Clave | Predeterminado | Validación | Efecto | Secreto |
|---|---|---|---|---|
| `Api:BaseUrl` | Sin valor en `appsettings.json`; `appsettings.Development.json` apunta a la API desplegada en Railway | URL HTTPS absoluta, sin credenciales, query, fragmento ni `\` (`SesionCliente.TryBaseUrl`) | Raíz de la API para todos los clientes | No |
| `ASPNETCORE_ENVIRONMENT` | `Development` local; `Production` en el `Dockerfile` | — | Errores, HSTS y proxy | No |
| `PORT` | `8080` | — | Puerto HTTP del contenedor | No |
| `AllowedHosts`, `Logging:LogLevel:*` | `*`; `Information` / `Warning` | — | ASP.NET Core | No |

Para usar la API local definí `Api__BaseUrl=https://localhost:7053/`. Puertos locales: `http://localhost:5025` y `https://localhost:7054`.

Fijos en código: espera HTTP de 15 s (45 s para el asistente) y respuesta máxima de 64 KB en autenticación y 16 MB en listados (`Program.cs`, `SesionCliente`, `AsistenteCliente`).

## Mobile

| Ajuste | Predeterminado | Validación y efecto | Secreto | Dónde |
|---|---|---|---|---|
| `EXPO_PUBLIC_API_URL` | — | Origen HTTPS sin credenciales, ruta, query ni fragmento (`services/Http/apiRoot.ts`); inválido muestra un aviso de configuración | No; queda dentro del bundle | Terminal local; EAS |
| `android.config.googleMaps.apiKey` | No está declarado en `app.json` | `ServiceMap` lo lee: sin clave, el mapa se oculta en Android fuera de Expo Go | TBD (owner: TBD) | `app.json` |
| `name`, `slug`, `scheme`, `version`, `owner`, `extra.eas.projectId`, `android.package` | Ver [`app.json`](../../src/Mobile/app.json) | Identidad de la app | No | `app.json` |
| Permisos y textos de cámara y ubicación | Ubicación solo en primer plano | Permisos del dispositivo | No | `app.json` (`plugins`) |
| Perfiles `development`, `preview`, `production` | Ver [`eas.json`](../../src/Mobile/eas.json) | `preview` genera APK; cada perfil usa el entorno EAS homónimo | No | `eas.json` ([guía](../how-to/mobile-apk-eas.md)) |

## Regenerar `openapi.json`

[`openapi.json`](openapi.json) es generado. La API solo lo expone en `Development`. Desde la raíz del repositorio, en PowerShell, con .NET 10, Node y el puerto 5399 libre; no usa secretos ni se conecta a una base (la cadena es inválida a propósito):

```powershell
$work = Join-Path $env:TEMP 'berruti-openapi'
$names = 'ASPNETCORE_ENVIRONMENT', 'Jwt__Key', 'ConnectionStrings__Berruti'
$previous = @{}; foreach ($n in $names) { $previous[$n] = [Environment]::GetEnvironmentVariable($n, 'Process') }
$process = $null
try {
    dotnet build src/Api/API-Berruti/API-Berruti/API-Berruti.csproj --artifacts-path $work --disable-build-servers --nologo -v q
    if ($LASTEXITCODE -ne 0) { throw 'build failed' }
    $bytes = New-Object byte[] 48; [Security.Cryptography.RandomNumberGenerator]::Create().GetBytes($bytes)
    $env:ASPNETCORE_ENVIRONMENT = 'Development'
    $env:Jwt__Key = [Convert]::ToBase64String($bytes)
    $env:ConnectionStrings__Berruti = 'server=invalid.invalid;port=1;database=none;user=none;password=none'
    $dir = Join-Path $work 'bin\API-Berruti\debug'
    $process = Start-Process dotnet -ArgumentList 'API-Berruti.dll', '--urls', 'http://127.0.0.1:5399' -WorkingDirectory $dir -PassThru -WindowStyle Hidden
    $out = Join-Path (Get-Location) 'docs\reference\openapi.json'
    $ok = $false
    for ($i = 0; $i -lt 30 -and -not $ok; $i++) {
        Start-Sleep -Seconds 1
        if ($process.HasExited) { throw 'API exited' }
        try { Invoke-WebRequest http://127.0.0.1:5399/openapi/v1.json -UseBasicParsing -OutFile $out; $ok = $true } catch { }
    }
    if (-not $ok) { throw 'OpenAPI not available' }
    @'
const fs = require('fs'), file = 'docs/reference/openapi.json';
const { openapi, ...rest } = JSON.parse(fs.readFileSync(file, 'utf8').replace(/^\uFEFF/, ''));
delete rest.servers;
const marker = 'generated by MapOpenApi (see docs/reference/configuration.md); do not edit by hand';
fs.writeFileSync(file, JSON.stringify({ openapi, 'x-generated': marker, ...rest }, null, 2) + '\n');
'@ | node -
} finally {
    if ($process -and -not $process.HasExited) { Stop-Process -Id $process.Id }
    foreach ($n in $names) { [Environment]::SetEnvironmentVariable($n, $previous[$n], 'Process') }
}
```

El documento no declara esquemas de seguridad ni los códigos de rechazo: para eso están [roles y permisos](roles-permissions.md), [errores](errors.md) y [la API](api.md).

## Hallazgos

- `appsettings.Development.json` de Web fija `Api:BaseUrl` en la API de Railway, así que la Web local apunta al despliegue si no se define `Api__BaseUrl`. El [tutorial](../tutorials/first-local-run.md) dice que sin la variable `/ingreso` muestra un error de configuración; eso contradice el archivo.
- `Program.cs` y `ParametrosOpenRouter.cs` mencionan user-secrets para `OpenRouter:ApiKey`, pero el proyecto no declara `UserSecretsId`.

## Preguntas abiertas

- TBD (owner: TBD): ¿quién responde por la configuración de cada aplicación?
- TBD (owner: TBD): ¿Mobile necesita una clave de Google Maps en el APK, y dónde se guardaría?
- TBD (owner: TBD): ¿el valor de `Api:BaseUrl` en `appsettings.Development.json` es intencional?
