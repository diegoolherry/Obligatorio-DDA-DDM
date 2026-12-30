---
title: Pruebas en CI
owner: TBD
sources:
  - .github/workflows/tests.yml
  - scripts/ci/
verified: 4048572
status: current
---

# Pruebas en CI

El workflow [`tests.yml`](../../.github/workflows/tests.yml) corre en cada PR a `main`, en cada push a `main` y a mano (pestaña Actions, «Run workflow»). Compila, ejecuta todas las suites de `tests/` y sigue aunque una falle. Un push nuevo cancela la corrida anterior de la misma rama, `main` incluida.

## Qué corre

1. Las pruebas del propio ejecutor (`scripts/ci/*.test.mjs`).
2. `npm ci` y `npm run typecheck` en `src/Mobile`.
3. API y Web en Release con las advertencias como error. Los avisos de auditoría de NuGet (`NU1900` a `NU1904`) se muestran pero no hacen fallar: ni una publicación nueva ni un feed inaccesible deben romper un PR ajeno.
4. `node scripts/ci/run-suites.mjs`: compila en Debug cada proyecto de `tests/`, ejecuta las suites .NET y Node, y después las de MySQL contra el MySQL 8 de la máquina de GitHub, con bases y claves creadas en esa corrida. No usa secretos del repositorio.

La corrida usa la zona horaria UTC y la cultura por defecto del runner, sin ajustes. Si una suite solo falla ahí, es un dato para investigar.

## Leer una falla

- El **resumen** de la corrida tiene una tabla con cada suite, su resultado y su duración. Se completa a medida que terminan.
- En el log del paso «Suites .NET, Node y MySQL», buscá `FALLÓ`. Cada suite fallida deja su salida en un grupo plegado «Log de …».
- Una anotación de error que empieza con `tests/...` indica un problema de cobertura: algo que no se ejecutaría, una entrada vieja o incompleta en la configuración, o una suite con MySQL sin receta. En tu máquina se ve como `ERROR: tests/...`.
- Cada suite tiene 10 minutos para todos sus pasos (la compilación se limita aparte).
- Una suite .NET que termina sin imprimir nada cuenta como falla.
- Una suite Node con pruebas omitidas o sin pruebas cuenta como falla. Lo habitual es que falte `npm ci`.

## Ejecutar lo mismo en tu máquina

Desde la raíz, con .NET 10 y Node 24:

```sh
cd src/Mobile && npm ci && npm run typecheck && cd ../..
node --test scripts/ci/*.test.mjs
node scripts/ci/run-suites.mjs --offline
```

`--offline` omite las suites de MySQL y lo informa. Sin ese flag, el ejecutor **borra y crea bases**, así que se niega a correr fuera de GitHub Actions. Para probar una suite de MySQL a mano, seguí [verificar la compra](purchase-test-checks.md) o [persistencia MySQL](mysql-persistence-checks.md).

## Sumar una suite

Creá `tests/<Nombre>/` con un `.csproj` (se ejecuta con `dotnet run`) o con archivos `*.test.mjs` (`node --test`). No hay que registrarla. Si necesita argumentos, agregalos en `offline`, en [`config.mjs`](../../scripts/ci/config.mjs): cada lista es una corrida, y `[[]]` (el valor por defecto) es una sola corrida sin argumentos.

Solo se ejecuta lo que está en la raíz de la carpeta. Un `.csproj` o una prueba en una subcarpeta, un `*.test.js` o `*.test.ts`, un `*.ps1` o `*.sh`, y cualquiera de esos sueltos en `tests/`, hacen fallar la corrida.

## Agregar una receta MySQL

Toda suite que lea `BERUTI_MYSQL_*`, use `--allow-test-db-writes` o lea `mysql-tests.json` necesita una entrada en `recetas`. Cada corrida empieza con la base vacía y ejecuta sus pasos en orden. Cada una necesita al menos un paso con `comprueba: true`, y alguno tiene que ser de la propia suite:

| Paso | Efecto |
| --- | --- |
| `{ args: [...] }` | Ejecuta la suite con esos argumentos. |
| `comprueba: true` | Exige al menos un `PASS` en la salida: un plan no cuenta. |
| `fixtureCompras` | Migra y siembra `berruticomprastests` con `MySqlPurchase --prepare`. |
| `{ suite: 'Otra', ... }` | Usa otro proyecto de `tests/` para preparar datos. |
| `{ esquema: true }` | Aplica las migraciones a `berrutiauthtests`. |
| `{ semilla: 'archivo.sql' }` | Carga los contadores desde `scripts/database/`. |

## Excluir una carpeta

Agregala en `exclusiones` con el motivo; sin motivo, la corrida falla. Las suites de `obligatorias` (autorización, pagos, QR, abonos y concurrencia) no se pueden excluir. Hoy solo quedan afuera `ApiLocalEnv` y `LocalMigrationDiagnostics`, que necesitan Windows PowerShell.
