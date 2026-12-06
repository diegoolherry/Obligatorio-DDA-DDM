# Desplegar la API y MySQL en Railway (FIN-024)

Guía para desplegar la API y una base MySQL administrada en [Railway](https://railway.com). Web y Mobile no se despliegan: solo apuntan a la URL pública por configuración. Es una demostración académica: **datos ficticios, pagos Mercado Pago solo en TEST, ninguna credencial real**.

**Decidido (Diego, 2026-12-06):** plataforma Railway; en Producción la API acepta cualquier host/puerto/base si el usuario no es `root` y tiene contraseña; confía en `X-Forwarded-Proto`/`X-Forwarded-For` del proxy; y un comando de pre-deploy migra y siembra sin borrar nada.

## Estado

| Ítem | Estado |
| --- | --- |
| Código: validación de conexión en Production, encabezados del proxy, `--inicializar-despliegue`, `Dockerfile`, `railway.json` | Implementado en la rama `feature/fin-024-deploy-railway`; cubierto por pruebas unitarias (ver el PR para el resultado ejecutado). |
| Build de la imagen Docker | **No verificado** localmente. |
| Despliegue real en Railway, migración y seed remotos | **Pendiente.** |
| Recorrido ingreso, búsqueda y compra TEST contra la URL pública (Web y Mobile) | **Pendiente.** |
| Plan de Railway, costo y límites | **Pendiente de aprobación del equipo**; se anota en el PR antes de desplegar: `<plan, costo y límites: completar en el PR>`. No hay cifras en este documento. |

## 1. Desplegar

1. En Railway, creá un proyecto nuevo y agregá el servicio **MySQL** (plantilla de base de datos).
2. Agregá un servicio desde el repositorio de GitHub. En *Settings → Source → Root Directory* ingresá `src/Api/API-Berruti`. Railway lee ahí [`railway.json`](../../src/Api/API-Berruti/railway.json) y construye con el [`Dockerfile`](../../src/Api/API-Berruti/Dockerfile).
3. Creá el usuario de la aplicación en MySQL (sección 2) y cargá las variables (sección 3).
4. En *Settings → Networking* del servicio de la API, generá un dominio público. Railway termina HTTPS y reenvía HTTP al contenedor, que escucha en `PORT`.
5. Desplegá. Antes de iniciar cada versión, Railway ejecuta `dotnet API-Berruti.dll --inicializar-despliegue`: exige `DemoSeed__Contrasena`, aplica las migraciones pendientes y siembra la demo **solo si no hay usuarios**. Nunca borra tablas. Si la configuración es inválida termina con código 2 y el deploy falla.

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
| `MercadoPago__AccessToken` | Token **TEST**. |
| `MercadoPago__ExpectedSellerId` | Id de usuario del dueño del token TEST. |
| `MercadoPago__ExpectedSiteId` | Sitio esperado (`MLU`). |
| `MercadoPago__TestCredentialOriginConfirmed` | `true` solo si confirmaste en el panel que la credencial es TEST ([detalle](purchase-test-checks.md)). |
| `OpenRouter__ApiKey` | **No aplica** hasta FIN-022: el código todavía no la lee. |

Notas:

- Host, puerto y base se toman de la red privada con la sintaxis de referencia `${{MySQL.MYSQLHOST}}` (ajustá `MySQL` al nombre real del servicio). **No** uses `MYSQLUSER`/`MYSQLPASSWORD`: son de `root`, y la API los rechaza. Usuario y contraseña son los de la sección 2.
- Si la contraseña tiene `;` o `=`, la cadena de conexión se rompe: generala alfanumérica.
- En Production los tiempos son 15 s de conexión y 30 s por comando; el pre-deploy usa 300 s por comando.
- `ASPNETCORE_ENVIRONMENT=Production` ya lo fija el `Dockerfile`.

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
- Mobile: `EXPO_PUBLIC_API_URL=https://<dominio>.up.railway.app` y reiniciar Metro con `-c`.

## Límites conocidos

- El build de la imagen no se verificó localmente.
- El proxy se confía solo en Production; fuera de ella la API ignora `X-Forwarded-*` y sigue exigiendo HTTPS directo.
- La demo desplegada no autoriza credenciales ni usuarios reales ni cobros reales.
- Sin revocación de JWT (riesgo ya aceptado, ver [contratos de autenticación](../reference/auth-contracts.md)).
