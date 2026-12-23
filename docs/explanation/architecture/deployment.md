---
title: Despliegue
owner: TBD
sources:
  - .github/workflows/**
  - src/Api/API-Berruti/Dockerfile
  - src/Api/API-Berruti/railway.json
  - src/Api/API-Berruti/API-Berruti/Data/InicializacionDespliegue.cs
  - src/Api/API-Berruti/API-Berruti/Data/EsperaBaseDormida.cs
  - src/Api/API-Berruti/API-Berruti/Security/Authentication/Configuracion*.cs
  - src/Web/Web-App/Dockerfile
  - src/Web/Web-App/Web-App/Security/**
  - src/Web/Web-App/Web-App/appsettings*.json
  - src/Mobile/eas.json
  - src/Mobile/app.json
verified: 6422ca7
status: current
---

# Despliegue

Qué corre dónde. Los pasos están en las guías: [Railway](../../how-to/deploy-railway.md), [APK con EAS](../../how-to/mobile-apk-eas.md) y [direcciones locales](../../how-to/client-api-configuration.md).

```mermaid
flowchart TB
    repo["Repositorio en GitHub"]
    actions["GitHub Actions<br/>valida documentación"]
    subgraph railway["Railway, Production"]
        proxy["Proxy de Railway<br/>termina HTTPS"]
        web["Servicio web<br/>contenedor .NET"]
        api["Servicio api<br/>contenedor .NET"]
        db[("MySQL administrada")]
    end
    eas["EAS Build<br/>perfil preview"]
    apk["APK en Android"]
    navegador["Navegador"]
    repo -->|"evento de pull request"| actions
    repo -->|"integración de GitHub (HTTPS)"| railway
    navegador -->|"HTTPS y wss"| proxy
    apk -->|"HTTPS"| proxy
    proxy -->|"HTTP y WebSocket internos"| web
    proxy -->|"HTTP interno"| api
    web -->|"HTTPS por URL pública"| proxy
    api -->|"MySQL sobre TCP, red privada"| db
    eas -->|"descarga HTTPS"| apk
```

## Ambientes

| Ambiente | Dónde corre | Cómo se publica | Datos |
| --- | --- | --- | --- |
| Local (`Development`) | API y Web con el SDK de .NET, MySQL local, Mobile con Metro | Ejecución manual ([tutorial](../../tutorials/first-local-run.md)) | Ficticios y descartables |
| Pruebas locales (`AuthenticationTests`, `PurchaseTests`) | Bases MySQL locales separadas, exigidas por `ValidarConexion` | Ejecución manual de `tests/` | Ficticios |
| Production | Railway: `web`, `api` y MySQL ([URL y plan](../../how-to/deploy-railway.md)) | Railway construye desde el repositorio | Ficticios, pagos TEST ([informe, §6](../../project-report.md#6-ambientes-factibilidad-y-recursos)) |
| Mobile `preview` | APK en dispositivo Android contra Production | `eas build`, manual | Los de Production |

En local, la Web no apunta por defecto a la API local: [`appsettings.Development.json`](../../../src/Web/Web-App/Web-App/appsettings.Development.json) fija `Api:BaseUrl` a la API de Production. Para usar la local hay que sobrescribir `Api__BaseUrl` ([opciones](../../how-to/client-api-configuration.md#opciones-consumidas-por-los-clientes)).

No hay un ambiente de staging definido. `eas.json` declara además los perfiles `development` y `production`; la guía indica que solo se usa `preview`.

## Servicios

| Servicio | Imagen y arranque | Particularidades |
| --- | --- | --- |
| API | [`Dockerfile`](../../../src/Api/API-Berruti/Dockerfile): HTTP en `PORT` (8080 por defecto), usuario no root | [`railway.json`](../../../src/Api/API-Berruti/railway.json) define el pre-deploy y reinicio `ON_FAILURE` (3 intentos). `EsperaBaseDormida` espera a MySQL solo en Production |
| Web | [`Dockerfile`](../../../src/Web/Web-App/Dockerfile): igual esquema de puerto | Sin `railway.json` ni pre-deploy; se configura en el panel. `/health` y una sola réplica ([guía, §7](../../how-to/deploy-railway.md#7-desplegar-el-servicio-web-fin-027)) |

Las variables de cada servicio están en la [guía, §3 y §7](../../how-to/deploy-railway.md#3-variables-de-la-plataforma); los secretos viven en la plataforma.

## CI

El único workflow es [`docs-validation.yml`](../../../.github/workflows/docs-validation.yml). En cada pull request hacia `main`:

1. valida que `docs/tasks.json` sea JSON;
2. ejecuta `git diff --check` entre la base y el commit del PR.

No compila, no ejecuta pruebas y no despliega.

## Flujo de despliegue

1. El cambio se integra en `main` mediante pull request.
2. Railway construye cada servicio con su `Dockerfile`, desde su *Root Directory*.
3. Antes de iniciar la API ejecuta `dotnet API-Berruti.dll --inicializar-despliegue` (`InicializacionDespliegue`): aplica migraciones pendientes y siembra solo si no hay usuarios; si falla, el deploy falla.
4. El APK se compila aparte y a mano; la URL de la API queda incorporada en cada APK.

> Inferido: el paso 2 se dispara automáticamente con cada push a `main`. La guía lo asocia a la conexión del repositorio desde el panel; esa configuración no está versionada.

## Preguntas abiertas

- (owner: TBD) ¿Es intencional que la Web en `Development` use la API de Production?
- (owner: TBD) ¿`api` y `web` redespliegan automáticamente con cada push a `main`?
- (owner: TBD) ¿Debe el CI compilar y ejecutar las pruebas antes de fusionar?
- (owner: TBD) ¿Cómo se vuelve a una versión anterior si un despliegue o una migración falla? No hay procedimiento documentado.
- (owner: TBD) ¿Hay respaldo periódico de la base de Production?
