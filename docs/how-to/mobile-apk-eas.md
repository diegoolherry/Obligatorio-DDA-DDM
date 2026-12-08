# Publicar Mobile como APK instalable (EAS Build preview)

Guía para generar un APK Android que se instala por enlace y funciona **sin Metro**, apuntando a la API desplegada en Railway ([despliegue](deploy-railway.md)). Corresponde a la «Estación 3 - Previews internas» de la guía docente *Publicación de una App Expo con TypeScript* (02_Guía_de_Publicación_Expo.pdf). Es una demostración académica: datos ficticios y pagos Mercado Pago solo en TEST.

Fuera de alcance: iOS (el IPA Ad Hoc exige la membresía paga de Apple y registrar cada iPhone con `eas device:create`) y la publicación en tiendas (perfil `production`, AAB y `eas submit`).

## Qué está versionado

| Archivo | Qué define |
| --- | --- |
| `src/Mobile/app.json` | `android.package` = `com.diegoolherry.berruti` (identificador nativo, **no cambiarlo** después de instalar) y `version` visible. |
| `src/Mobile/eas.json` | Perfiles `development` (cliente de desarrollo con Metro), `preview` (`distribution: internal`, `android.buildType: apk`) y `production` (`autoIncrement`). Cada perfil usa el entorno de EAS homónimo. |

La URL de la API **no** está en el repositorio: es una variable del entorno `preview` de EAS.

## 1. Requisitos (una sola vez)

1. Node.js 22.13 o superior y una cuenta gratuita en [expo.dev](https://expo.dev).
2. Desde `src/Mobile`:

   ```powershell
   npx eas-cli@latest login
   npx eas-cli@latest init
   ```

   `eas init` crea el proyecto en Expo y agrega `extra.eas.projectId` y `owner` a `app.json`: commitear ese cambio.
3. Cargar la URL pública de la API en el entorno `preview`:

   ```powershell
   npx eas-cli@latest env:set --environment preview --name EXPO_PUBLIC_API_URL --value https://api-production-197d1f77.up.railway.app --visibility plaintext
   ```

   Es el comando `eas env:set` de la guía docente; sirve tanto para crear la variable como para cambiarla (en `eas-cli` 28, `env:create` y `env:update` están deprecados).

> **Regla de oro (guía docente):** el prefijo `EXPO_PUBLIC_` incrusta el valor en el JavaScript del APK. Solo la URL de la API lo usa; ningún JWT, clave de Mercado Pago u OpenRouter ni contraseña lleva ese prefijo.

## 2. Controles antes de compilar

Desde `src/Mobile`:

```powershell
npx tsc --noEmit
npx expo-doctor
$env:EXPO_PUBLIC_API_URL = "https://api-production-197d1f77.up.railway.app"; npx expo config --type public
```

El último comando muestra la configuración pública que viaja en el APK: revisar que no aparezca ningún secreto. Desde la raíz del repositorio, correr también las pruebas Mobile (`node --test tests/Mobile*/*.test.mjs`).

## 3. Compilar el APK

```powershell
npx eas-cli@latest build --platform android --profile preview
```

La compilación corre en los servidores de Expo (no hace falta Android Studio). La primera vez EAS ofrece generar el keystore de firma: aceptar y dejar que EAS lo guarde. Al terminar, la terminal y el panel de expo.dev muestran un **enlace y un QR** de descarga.

## 4. Instalar

- Abrir el enlace (o escanear el QR) en el Android y descargar el `.apk`; Android pide permitir instalar apps de esa fuente.
- Alternativas de la guía docente: Google Drive, USB o `adb install -r archivo.apk`.
- No se necesita Metro ni cuenta de Play Store. Expo Go no sirve para validar la demo final: hay que probar en este APK.

La primera consulta puede tardar: si la API o MySQL de Railway están dormidos, despertar toma unos segundos y Mobile espera hasta 20 s por pedido ([detalle](deploy-railway.md)).

## 5. Actualizar el APK o cambiar la URL de la API

- **Código nuevo:** volver a correr el paso 3 e instalar el nuevo APK encima. Si Android rechaza la instalación (firma distinta o `versionCode` inferior), desinstalar la app anterior primero.
- **Otra URL de API:** `npx eas-cli@latest env:set --environment preview --name EXPO_PUBLIC_API_URL --value https://<dominio>.up.railway.app --visibility plaintext` y recompilar. La URL queda fija dentro de cada APK: cambiar la variable no modifica los APK ya instalados.

## Límites conocidos

- **Cierre al abrir el APK (corregido):** el primer APK se cerraba en la pantalla de carga con `Failed to create an instance of class androidx.work.impl.WorkDatabase.canonicalName`. `react-native-maps` trae WorkManager 2.9.1 y R8 (activo en los builds release de SDK 58) borra constructores que WorkManager crea por reflexión ([react-native-maps#6044](https://github.com/react-native-maps/react-native-maps/issues/6044)). `app.json` agrega con `expo-build-properties` las reglas `-keep` del arreglo propuesto en [#6045](https://github.com/react-native-maps/react-native-maps/pull/6045); quitarlas cuando una versión de `react-native-maps` las incluya.
- **Mapa de «Ubicación del servicio» (FIN-016):** `react-native-maps` usa el SDK de Google Maps, que necesita una clave de API propia compilada en el APK; Expo Go trae la suya, el APK no. Sin clave, el APK cerraba la app al deslizar «Ubicación del servicio» (lo observó Enzo el 2026-12-08, antes de este cambio). Por decisión de Diego («Sin clave: ocultar el mapa») el APK no monta el mapa cuando no hay clave de Google Maps en la configuración nativa de Android y muestra «Mapa no disponible en esta versión»; Expo Go e iOS lo conservan. Con una clave en la configuración nativa (fuera del repositorio) el mapa vuelve a mostrarse.
- **Leer el error de un cierre:** con depuración USB activa, `adb logcat -b crash` muestra la excepción. En Xiaomi hay que activar además «Instalar vía USB» para instalar con `adb install`.
- El perfil `development` requiere instalar `expo-dev-client`, que no está agregado: solo se usa el perfil `preview`.
- iOS y tiendas, fuera de alcance (ver arriba).
