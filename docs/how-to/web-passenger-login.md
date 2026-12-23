# Ingreso Web de demostración

## Flujo mínimo

Anónimo → enviar correo y contraseña ficticios → ocupado (sin envíos duplicados) → sesión confirmada por respuesta válida, o validación/rechazo/red/servidor/configuración → reintentar conservando el correo. La contraseña nunca se muestra como texto ni se devuelve en mensajes; se borra después del envío.

Sesión → cerrar sesión → ocupado → anónimo solo tras `204`; si falla, indicar **salida no confirmada** y conservar el token solo en memoria para reintentar. Un `401` autenticado elimina la sesión local inválida. Con JWT sin estado (FIN-005) la salida `204` no revoca nada en el servidor: el token descartado sigue válido hasta su vencimiento (7 días, riesgo aceptado, ver [contratos](../reference/auth-contracts.md#decisiones-de-fin-005-jwt-y-hash-de-contraseñas)). Respuestas tardías no recuperan sesiones descartadas.

Una vez autenticado, **Comprobar acceso de administrador** consulta la prueba de lectura existente `GET /api/autenticacion/prueba-administrador`. No elige ni concede roles y no abre un panel operativo: la API decide `200`, `403` o `401`. El botón comparte el bloqueo de solicitudes y muestra progreso y resultado; tras fallo de red/servidor puede reintentarse. Un `403` no borra la sesión. Ingreso y salida siguen siendo los mismos para pasajero y administrador.

Una acción principal por estado; etiquetas persistentes y estados accesibles. Solo la API autoriza: la visibilidad local no acredita permisos. Sin pantallas de negocio ni nueva identidad visual.

## Configuración y alcance

El navegador debe abrir `/ingreso` por **HTTPS de Web**: el perfil existente `https` declara `https://localhost:7054` (además de HTTP en 5025). No alcanza con configurar HTTPS para la API. El guard previo a la redirección rechaza HTTP en `/ingreso`, sin distinguir mayúsculas e incluyendo segmentos posteriores, con `400`, texto plano y `Cache-Control: no-store`, sin redirigir ni procesar/renderizar el formulario. Esto también falla cerrado cuando no se conoce un puerto HTTPS; el perfil `http` no habilita el ingreso. No se cambian perfiles, puertos ni certificados.

Las demás páginas y el hub compartido `/_blazor` conservan su comportamiento previo: no hay bloqueo HTTP global ni cambio de transporte SignalR. Cargar el formulario por HTTPS debe usar el transporte seguro normal de InteractiveServer; su comportamiento real en navegador/circuito y la confianza TLS siguen pendientes. No desactivar validación TLS.

El cliente consume `Api:BaseUrl` (variable pública `Api__BaseUrl`). Debe ser una URL HTTPS absoluta sin credenciales, query ni fragmento. Ausencia o valor inválido produce un error local accionable, sin enviar solicitudes. Ejemplo configurable del perfil existente: `https://localhost:7053/`; no demuestra certificado confiable ni API disponible. No colocar tokens, contraseñas ni datos de DB en esa opción.

El servicio es scoped por circuito InteractiveServer; una instancia/circuito nuevos son anónimos. Una reconexión del mismo circuito puede conservar memoria. No usa cookies ni almacenamiento persistente, encabezados Authorization globales ni redirecciones automáticas. El token viaja únicamente en cada solicitud protegida. La pérdida del circuito descarta el token en el cliente; el servidor no guarda estado. El cliente solo valida la forma del JWT (tres segmentos base64url) y no lo decodifica.

`/ingreso` usa los estilos del sistema de diseño (`wwwroot/app.css`) y declara InteractiveServer solo por página. Usar únicamente cuentas ficticias locales.

## Verificación desde la raíz

```sh
dotnet run --project tests/WebAuthentication/WebAuthentication.csproj --no-launch-profile
dotnet build src/Web/Web-App/Web-App.slnx --no-restore --nologo
dotnet run --project tests/AuthenticationContracts/AuthenticationContracts.csproj --no-launch-profile
git diff --check
```

Ampliación administrativa: Web `83/84` en RED estructural (faltaba la acción), luego `84/84` PASS; API `46/46` con matrices de permisos de cobrador/administrador y build Web exit 0, sin advertencias/errores. La nueva cobertura de servicio usa cuenta ficticia administrativa, GET/Bearer, denegación, red/servidor, reintento, logout y aislamiento; la conexión del botón se comprueba **estructuralmente**, no mediante renderizado ni navegador. Verificación independiente: conforme offline, reprodujo Web84/84, API46/46 y build sin advertencias/errores, exit 0; no encontró bloqueadores concretos. Comprobación real y revisión de Enzo pendientes en el [seguimiento](../../odd/tasks/mvp-001-05-admin-auth.md).

Las pruebas deterministas utilizan HttpMessageHandler ficticio, DTOs propios y DI real sin red ni DB. W1 compone el guard con HttpsRedirectionMiddleware real, configuración vacía y direcciones HTTP-only en memoria: reproduce el paso al siguiente middleware sin puerto HTTPS, comprueba rechazo exacto de ingreso HTTP y preservación de las rutas hermanas. El orden en Program.cs se comprueba estructuralmente, no mediante red. No prueban TLS, MySQL, navegador ni circuito interactivo real. La prueba manual de ingreso, permisos, cierre y reconexión en navegador, y la integración HTTPS/API, siguen pendientes de verificación separada.

## Crear cuenta de pasajero (FIN-023)

`/registro` (enlace «Crear cuenta» en el menú y «¿No tenés cuenta? Creá una» en `/ingreso`, solo sin sesión) envía `POST /api/autenticacion/registro` con `{ nombre, correo, contrasena }` mediante `RegistroCliente`, que usa el mismo cliente nombrado `Autenticacion` y la validación de `Api:BaseUrl`. El formulario valida en el cliente con las mismas reglas y mensajes que la API (nombre ≤ 100, correo válido ≤ 254, contraseña de 8 a 255), deshabilita los campos y muestra «Creando cuenta…» mientras envía, y borra la contraseña tras cada envío. Un `409 correoRegistrado` se muestra con el mensaje del servidor y marca el campo de correo; red, tiempo agotado y `5xx` se pueden reintentar conservando nombre y correo. El alta nunca abre sesión ni guarda token: tras el `201`, `RegistroPendiente` (scoped por circuito, sin URL ni query) lleva el correo a `/ingreso`, que lo precarga, muestra el aviso de cuenta creada y lo consume una sola vez.

## Recuperar la contraseña (FIN-044)

«Olvidé mi contraseña» en `/ingreso` abre `/recuperar-contrasena`, que envía `POST /api/autenticacion/recuperacion` y muestra el mensaje constante de la API: no indica si la cuenta existe. El enlace (solo en Development, en la consola de la API) abre `/restablecer-contrasena?token=…`, que pide la contraseña nueva y su confirmación (8 a 255 caracteres) y envía `POST /api/autenticacion/restablecimiento`. Tras el `204` descarta la sesión de la pestaña, avisa que se cerraron todas las sesiones y enlaza a `/ingreso`. Sin token, o ante `enlaceInvalido`, ofrece pedir otro enlace sin reintentar ese token. Fuera de Development la API responde `503` `recuperacionNoDisponible` y la página muestra ese mensaje.

El token queda solo en la memoria del circuito: la página lo quita de la barra de direcciones (recargar muestra «Enlace no válido»; abrí de nuevo el enlace recibido), no lo muestra ni lo guarda y lo envía únicamente a la API. Ambas páginas exigen HTTPS como `/ingreso` y responden con `Cache-Control: no-store` y `Referrer-Policy: no-referrer`. El nivel `Warning` de `Microsoft.AspNetCore` evita que el servidor Web registre la query; no lo bajes en un entorno con enlaces reales. Un proxy delante de la Web puede registrar la URL del primer pedido: la aplicación no lo controla.
