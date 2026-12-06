# Primer arranque local de los scaffolds

Objetivo: iniciar API, Web y Mobile en tu máquina. Los pasos 1 a 3 arrancan las bases y sus respuestas de plantilla; la sección [Demo completa](#demo-completa) lleva a la API y la Web con base local, ingreso y compra con Mercado Pago TEST. Para configurar el ingreso real, seguí las guías [API](../how-to/api-session-checks.md), [Web](../how-to/web-passenger-login.md) y [Mobile](../how-to/mobile-passenger-login.md).

La Web y Mobile muestran un aviso de proyecto académico: los datos de demostración son ficticios y los pagos usan el entorno TEST; el recorrido no representa la operación oficial. El aviso es contextual y no cambia la atribución del footer Web a la tabla de invierno 2026 publicada por la empresa. Verlo no acredita que una compra, validación o consumo de abonos se haya ejecutado o verificado.

## Antes de empezar

- Partí de la raíz del repositorio. Cada bloque de arranque comienza **desde la raíz, en una terminal separada**; no encadenes sus `cd`.
- API y Web declaran `net10.0` en [API-Berruti.csproj](../../src/Api/API-Berruti/API-Berruti/API-Berruti.csproj) y [Web-App.csproj](../../src/Web/Web-App/Web-App/Web-App.csproj). Usá SDK .NET 10; la verificación previa usó `10.0.401`. Si preferís Visual Studio, necesitás compatibilidad con ese SDK y `.slnx`; el IDE no se verificó.
- Mobile usa Expo `57.0.27`, React `19.2.3`, RN `0.86.3` y TypeScript `6.0.3`, fijados en [package.json](../../src/Mobile/package.json) y [package-lock.json](../../src/Mobile/package-lock.json). Node `24.11.1` y npm `11.19.0` son el entorno observado, no un mandato de actualización. Usá Node compatible con esas dependencias.
- Para ver Mobile, necesitás un celular con un cliente Expo compatible y conectividad con Metro. La compatibilidad del dispositivo debe comprobarse; no presupongas que cualquier versión de Expo Go acepta el SDK.
- La instalación/restauración necesita acceso a los registros de paquetes. El arranque básico y las páginas de plantilla no requieren MySQL ni credenciales. El ingreso real sí necesita esquema/cuenta ficticia preparados, conexión privada de API, URL HTTPS y certificados válidos; sin eso no se declara funcional.

## 1. Iniciá API

PowerShell o Bash, desde la raíz:

```sh
cd src/Api/API-Berruti
dotnet build API-Berruti.slnx --nologo
dotnet run --project API-Berruti/API-Berruti.csproj --no-build --launch-profile http
```

El build restaura dependencias y debe finalizar sin errores. Esperá el mensaje de escucha en `http://localhost:5095` y entorno `Development`, según el perfil existente. Abrí `http://localhost:5095/weatherforecast`: se esperan cinco registros JSON de ejemplo. El [contrato real](../reference/api.md) se consulta en `http://localhost:5095/openapi/v1.json`.

## 2. Iniciá Web

En otra terminal PowerShell o Bash, desde la raíz:

```sh
cd src/Web/Web-App
dotnet build Web-App.slnx --nologo
dotnet run --project Web-App/Web-App.csproj --no-build --launch-profile http
```

Esperá escucha en `http://localhost:5025`. El perfil puede abrir el navegador; si no lo hace, abrí esa dirección. La ruta `/` es la página de inicio, que lista las líneas del catálogo de la API (sin la API muestra un error con «Reintentar»). Las páginas de plantilla Counter y Weather se eliminaron en FIN-010-03. `/ingreso` también declara interactividad por página, pero exige HTTPS: por HTTP devuelve `400`, sin renderizar el formulario. Recibir HTML no prueba la interactividad de Blazor ni consumo de la API.

### Para el ingreso: HTTPS en ambos servicios

Los perfiles `http` anteriores sirven al recorrido del scaffold, no al ingreso. Para esa función, estos comandos **reemplazan**, no duplican, el proceso HTTP respectivo. Cada bloque empieza desde la raíz en una terminal separada:

```sh
cd src/Api/API-Berruti
dotnet run --project API-Berruti/API-Berruti.csproj --no-build --launch-profile https
```

```sh
cd src/Web/Web-App
Api__BaseUrl="https://localhost:7053/" dotnet run --project Web-App/Web-App.csproj --no-build --launch-profile https
```

En PowerShell, definí antes `$env:Api__BaseUrl = "https://localhost:7053/"`. Sin esa variable pública, `/ingreso` muestra un error de configuración y no envía credenciales. No es un secreto: es la raíz HTTPS de la API, descrita en la [configuración cliente/API](../how-to/client-api-configuration.md).

Los perfiles declaran API `https://localhost:7053` y Web `https://localhost:7054/ingreso`. Son direcciones configuradas, **no TLS comprobado**: verificar certificados sin omitir su validación. Además hacen falta los datos/configuración privados indicados en las guías; cambiar de perfil no crea tablas/cuentas ni conecta automáticamente los clientes.

### Alternativa opcional: archivo privado solo para API

Los comandos nativos anteriores no cargan `.env`. Si elegís el launcher local
PowerShell 5.1, reemplazá solo el arranque API por este bloque desde la raíz:

```powershell
Copy-Item src/Api/API-Berruti/API-Berruti/api-local-config.example.txt src/Api/API-Berruti/API-Berruti/.env
# Completar privadamente ConnectionStrings__Berruti y Jwt__Key (aleatoria, >= 32 bytes); nunca pegar sus valores en chat/logs.
.\scripts\start-api-local.ps1
```

La ruta privada fija es `src/Api/API-Berruti/API-Berruti/.env`; el launcher no
depende del directorio actual y usa el perfil HTTPS existente. No ejecutés la
copia nuevamente sobre configuración ya completada. La copia vacía no configura
una DB sin contraseña, no cambia cuentas ni demuestra login/TLS. El archivo es
texto plano, no una bóveda; es solo API, nunca Mobile ni `EXPO_PUBLIC`. La
[sintaxis limitada y las garantías de entorno](../how-to/api-session-checks.md#arranque-opcional-con-env-solo-api-powershell-51)
aceptan comentarios/líneas vacías, esas dos claves obligatorias y, de forma opcional, las cuatro
`MercadoPago__*` de TEST (ver [Mercado Pago TEST de punta a punta](../how-to/purchase-test-checks.md#mercado-pago-test-de-punta-a-punta)), cada una una vez con valor literal, sin
comillas exteriores, `export` ni interpolación. El guard API sigue vigente.

## 3. Iniciá Mobile

En otra terminal PowerShell o Bash, desde la raíz:

```sh
cd src/Mobile
npm ci
npm run typecheck
npm start
```

`npm ci` usa el lockfile existente; no ejecutes `npm audit fix` para resolver este arranque. Esperá el mensaje de Metro y el QR/dirección de conexión. Conectá el cliente compatible del celular en la misma red. La app usa Expo Router: cada pantalla es un archivo de [src/app](../../src/Mobile/src/app/) y [_layout.tsx](../../src/Mobile/src/app/_layout.tsx) define la barra inferior de pestañas Buscar viaje, Ingreso, Tickets, Abonos, Validar, Compartir ubicación y Ubicación del servicio, con íconos de `lucide-react-native` y áreas seguras. Cada sesión ve solo las pestañas de su rol: consultá la [guía Mobile](../how-to/mobile-passenger-login.md#pestañas-por-rol). Consume la URL pública `EXPO_PUBLIC_API_URL` para su servicio HTTP; sin una raíz HTTPS válida, al intentar ingresar muestra un error local y no envía credenciales. Configurar la URL no demuestra red, TLS ni autenticación: consultá la [guía Mobile](../how-to/mobile-passenger-login.md). El código de compra Mobile existe, pero no se ejecutó en el E2E del 2026-11-19.

Si necesitás túnel o aparece el error de ngrok de Windows, seguí [resolución de problemas](../how-to/troubleshooting.md); el túnel de Metro no publica la API. Para direcciones de servicios consultá [cliente/API](../how-to/client-api-configuration.md).

`npm run android` / `npm run ios` requieren un entorno compatible; `npm run export:android` exporta JavaScript, no compila una aplicación Android nativa.

Desde FIN-010-03, Web ya no enlaza Bootstrap: los estilos son los tokens del sistema de diseño en `wwwroot/app.css`. Los archivos de Bootstrap CSS `5.3.3` del PR #20 siguen en `wwwroot/lib`, sin uso.

## Demo completa

Recorrido con base local, ingreso y compra desde la Web. Usa solo datos ficticios.

1. **Requisitos.** Cuentas MySQL locales y el permiso de `scripts/database/grant-local-ddl.sql`, según [bases MySQL locales](../how-to/local-auth-database.md) y [recrear la base local](../how-to/local-database-reset.md).
2. **Base.** Desde la raíz, `scripts/reset-local-db.ps1`: recrea `berrutilocal`, aplica las migraciones, crea las cuentas demo y genera todo el catálogo (servicios, asientos y tarifas estimadas) desde hoy hasta el 31/12/2026, además del flujo demo Ombúes → Radial → Colonia todos los días y el cobrador demo asignado a todos los servicios ([detalle](../how-to/local-database-reset.md)). Te pide una contraseña ficticia y puede tardar unos minutos.
3. **API.** `scripts/start-api-local.ps1` (HTTPS, `https://localhost:7053`; requiere el `.env` privado descrito arriba).
4. **Web.** Con `Api__BaseUrl` en `https://localhost:7053/`, perfil `https` (ver "Para el ingreso").
5. **Ingreso.** Entrá a `https://localhost:7054/ingreso` con `pasajero.demo@example.test`, `cobrador.demo@example.test` o `admin.demo@example.test` y la contraseña ficticia del paso 2.
6. **Compra.** Para comprar con Mercado Pago TEST, seguí [Mercado Pago TEST de punta a punta](../how-to/purchase-test-checks.md#mercado-pago-test-de-punta-a-punta). Las compras requieren HTTPS en API y Web.

## 4. Cerrá lo que iniciaste

Presioná **Ctrl+C en cada una de tus tres terminales** y esperá el regreso al prompt. Detené solo los procesos que iniciaste; no cierres procesos ajenos por número de puerto. Si interrumpiste una ejecución, confirmá que tu terminal ya no mantiene el servidor antes de reintentarlo.

## Qué demuestra este recorrido

Estos comandos son instrucciones para tu ejecución, no resultados nuevos de este cambio documental. El [informe §7](../project-report.md#7-calidad-pruebas-y-gestión-de-configuración) distingue los builds y HTTP observados previamente por un verificador, los timeouts históricos de Metro y el arranque en celular reportado después por el usuario. Aquella comprobación .NET usó direcciones explícitas con `--no-launch-profile`, no estos perfiles. No acreditó TLS, interactividad del navegador ni integración Web/Mobile/API. La revisión cruzada de Enzo y la auditoría de dependencias siguen pendientes allí documentadas.
