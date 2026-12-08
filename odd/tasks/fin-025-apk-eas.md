# FIN-025: APK Android con EAS Build (preview)

Rama `feature/fin-025-apk-eas`, worktree `.worktrees/fin025-apk`, base `origin/main` b779fd7.
Fuente: `docs/tasks.json` FIN-025 y guía docente `02_Guía_de_Publicación_Expo.pdf` (Estación 3).

## Specs

- S1 (AC1): «src/Mobile/eas.json se versiona con los perfiles development, preview (distribution internal y android.buildType apk) y production, y app.json define un android.package estable y la versión visible.» Package elegido por Diego: `com.diegoolherry.berruti`.
- S2 (AC2): «EXPO_PUBLIC_API_URL apunta a la URL pública de Railway mediante una variable de entorno de EAS del entorno preview, sin cambiar el código; ningún secreto (JWT, claves de Mercado Pago u OpenRouter, contraseñas) usa el prefijo EXPO_PUBLIC_, y npx expo config --type public lo confirma.» URL: "https://api-production-197d1f77.up.railway.app".
- S3 (AC3): «Antes de compilar pasan npx tsc --noEmit, npx expo-doctor y las pruebas de tests/Mobile*; eas build --platform android --profile preview genera un APK descargable por enlace.»
- S4 (AC4): «En un Android físico, con el APK instalado y sin Metro, funcionan el ingreso, la búsqueda Ombúes–Colonia, la compra TEST y los tickets con QR contra Railway, incluida la espera cuando la API o MySQL están dormidos; si FIN-016 está integrado, el mapa se ve en el APK con su configuración nativa fuera del repositorio.» Decisión de Diego: «el mapa por ahora lo dejamos asi.» (sin clave de Google Maps; el mapa queda gris y pendiente). Desvío (L9): sin clave el mapa se oculta («Sin clave: ocultar el mapa»), no se ve en el APK; pendiente de aceptación de Enzo.
- S5 (AC5): «Una guía en docs/how-to explica cómo compilar, instalar y actualizar el APK y cambiar la URL de la API, y el informe registra el despliegue Mobile distinguiendo lo comprobado de lo pendiente (iOS y tiendas fuera de alcance).»

## Tasks

- T1 [S1] inline: backlog `in_progress`, `eas.json`, `app.json` (package). Done: 3570ac0, 8f9d71b.
- T2 [S2,S3] inline: verificaciones locales. `expo install --fix` (expo ~58.1.1, expo-location ~58.0.24, expo-router ~58.0.34) para que expo-doctor pase 20/20; tsc 0; tests Mobile 166/166; export android OK; config público sin secretos. Done: 772bd10. Verificador independiente (Risk item 5): S1 PASS, S2-config PASS, S3-local PASS, S5 FAIL (env:create/env:update deprecados) corregido en 30ea28c.
- T3 [S5] inline: guía `docs/how-to/mobile-apk-eas.md` y enlaces. Done: c7c6b53 (falta informe tras el build).
- T4 [S2,S3] Diego: cuenta Expo, `eas login`, `eas init`, variable de EAS y `eas build`. Pendiente de Diego: el verificador vio una sesión eas activa como `diegoolherry` (cuentas diegoolherry, diegoolherrys-team); confirmar con Diego antes de `eas init`.
- T4 resultado: build 536dc171-b128-4630-99fa-cbe25bc71f53 finished (versionCode 1, keystore remoto creado por EAS), enlace https://expo.dev/accounts/diegoolherrys-team/projects/berruti/builds/536dc171-b128-4630-99fa-cbe25bc71f53 (job 39m51s).
- T5 [S4,S5] Diego + agente: prueba en Android físico, informe, PR y revisión de Enzo.
- T5 progreso: S4 probado por Enzo salvo el mapa; S5 informe y guía actualizados; pendiente revisión cruzada (L8).

## Log

- L1 (Diego): «deberiamos movernos a main, ver q tarea podemos realizar, crear su rama y worktree y trabajar en ella»
- L2 (Diego): «dale vamos con FIN-025, creo q tengo un pdf sobre todo esto, nose si lo pase antes?»
- L3 (Diego): android.package `com.diegoolherry.berruti`; mapa: «porque se ve gris?»; «No tengo cuenta Expo todavía».
- L6 (Diego): «tengo un problema, abro y se cierra al toque la app.» Evidencia (adb logcat, Mi 11 Lite Android 13): FATAL `Failed to create an instance of class androidx.work.impl.WorkDatabase.canonicalName` en androidx.startup; causa react-native-maps#6044 (WorkManager 2.9.1 + R8 SDK 58). Decisión Diego: «Reglas keep con expo-build-properties»; mapa: «Lo pruebo primero y decidimos». Fix d3f3c99 (expo-build-properties ~58.0.12, extraProguardRules); tsc 0, expo-doctor 20/20, tests 166/166. Build #2 7069fc4d-db25-4851-80b0-80765cb88d5f FINISHED (versionCode 1). Pendiente: instalar y comprobar arranque en el dispositivo (Diego sin teléfono disponible); push de d3f3c99 sin autorizar.
- L5 (Diego): «pero seria mejor tenerlo desde expo ya o no?»; «listo, tengo diegoolherry´s team. Ya tiene un proyecto pero nose de que es.»; proyecto existente «se llama D-A-M, y no tiene nada creo yo» (no se toca); nombre «Berruti» y slug «berruti». Hecho: @diegoolherrys-team/berruti (projectId 44aacfe8-abd3-44aa-abb1-30a58f5ec68f), commit 7ab0415; EXPO_PUBLIC_API_URL creada en preview; build lanzado.
- L4 (Diego): PDFs `C:\Users\User\Downloads\01_El_Manual_de_Lanzamiento.pdf`, `Flujo_de_publicación_móvil.png`, `02_Guía_de_Publicación_Expo.pdf`; «el mapa por ahora lo dejamos asi.»; URL "https://api-production-197d1f77.up.railway.app".
- L7 (Diego): «hice la preba y hubo problemas, se arreglaron al parecer pero no lo e probado. 4- tiene la direccion de la api desplegada en railway.» Push de d3f3c99 al PR #187; build #2 7069fc4d (commit d3f3c99) en cola en EAS.
- L8 (Diego, 2026-12-08): «Enzo lo probo en su celu y anduvo todo» … «menos el mapa». Enzo probó el APK #2 (7069fc4d) sin Metro: ingreso, búsqueda Ombúes–Colonia, compra TEST, tickets con QR y la espera de Railway dormido; no entró a «Ubicación del servicio» (mapa sin comprobar en el APK). Modelo del celu de Enzo no informado. T5 avanzado: prueba S4 hecha salvo el mapa, informe (S5) registrado; pendiente la revisión cruzada de Enzo sobre el PR #187.
- L9 (Diego, 2026-12-08): Enzo informó que la app se cierra: «inicio sesion», «pongo de de ubicacion», «pongo el primero», «deslizo», «y se me sale». Causa: el mapa del pie de «Ubicación del servicio» monta MapView y el SDK de Google Maps cierra la app sin clave. Decisión de Diego: «Sin clave: ocultar el mapa». Hecho: `mapAvailable` (locationFormat.ts) y ServiceMap sin MapView en Android fuera de Expo Go sin clave; texto «Mapa no disponible en esta versión». Desvío de S4/AC4 pendiente de aceptación de Enzo.
