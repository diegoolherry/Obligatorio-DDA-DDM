import { test } from 'node:test';
import assert from 'node:assert/strict';
import { mkdirSync, mkdtempSync, readFileSync, rmSync, writeFileSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { dirname, join } from 'node:path';
import { fileURLToPath } from 'node:url';
import config from './config.mjs';
import { crearMySql } from './mysql.mjs';
import { correr, descubrir } from './run-suites.mjs';

const repo = join(dirname(fileURLToPath(import.meta.url)), '..', '..');
const base = { offline: {}, recetas: {}, exclusiones: {}, obligatorias: [], limiteMs: 60_000 };
const PASA = "import test from 'node:test';\ntest('ok', () => {});\n";

function repositorio(t, archivos) {
  const raiz = mkdtempSync(join(tmpdir(), 'ci-suites-'));
  t.after(() => rmSync(raiz, { recursive: true, force: true }));
  for (const [ruta, contenido] of Object.entries(archivos)) {
    mkdirSync(dirname(join(raiz, ruta)), { recursive: true });
    writeFileSync(join(raiz, ruta), contenido);
  }
  return raiz;
}

async function corrida(raiz, opciones = {}) {
  const lineas = [];
  const codigo = await correr({ raiz, config: base, env: {}, escribir: l => lineas.push(l), ...opciones });
  return { codigo, salida: lineas.join('\n') };
}

/** Simula dotnet: registra cada llamada y responde según `responder`. */
function dotnetFalso(responder = () => ({})) {
  const llamadas = [];
  const ejecutor = async (comando, args, opciones) => {
    llamadas.push([comando, ...args].join(' '));
    return { codigo: 0, salida: 'PASS: ok', vencido: false, ...responder(args, opciones) };
  };
  return { llamadas, ejecutor };
}

test('una carpeta que no se ejecuta ni está excluida hace fallar', async t => {
  const raiz = repositorio(t, { 'tests/Suelta/notas.md': 'x', 'tests/Bien/a.test.mjs': PASA });
  const { codigo, salida } = await corrida(raiz);
  assert.equal(codigo, 1);
  assert.match(salida, /tests\/Suelta.*no se ejecuta ni está excluida/);
  assert.match(salida, /OK\s+Bien \(node\)/);
});

test('una exclusión sin motivo hace fallar', async t => {
  const raiz = repositorio(t, { 'tests/Windows/a.ps1': 'x' });
  const { codigo, salida } = await corrida(raiz, { config: { ...base, exclusiones: { Windows: '  ' } } });
  assert.equal(codigo, 1);
  assert.match(salida, /Windows.*sin motivo/);
});

test('una exclusión o receta de una carpeta que ya no existe hace fallar', async t => {
  const raiz = repositorio(t, { 'tests/Bien/a.test.mjs': PASA });
  const { codigo, salida } = await corrida(raiz, {
    config: { ...base, exclusiones: { Vieja: 'motivo' }, recetas: { Borrada: { corridas: [] } }, offline: { Ida: [[]] } },
  });
  assert.equal(codigo, 1);
  for (const nombre of ['Vieja', 'Borrada', 'Ida']) assert.match(salida, new RegExp(`${nombre}.*no existe`));
});

test('una suite obligatoria no se puede excluir ni borrar', async t => {
  const raiz = repositorio(t, { 'tests/Pagos/a.test.mjs': PASA });
  const { codigo, salida } = await corrida(raiz, {
    config: { ...base, exclusiones: { Pagos: 'lenta' }, obligatorias: ['Pagos', 'Qr'] },
  });
  assert.equal(codigo, 1);
  assert.match(salida, /Pagos.*obligatoria.*excluir/);
  assert.match(salida, /Qr.*obligatoria.*no existe/);
});

test('una suite que abre MySQL sin receta hace fallar aunque su plan termine con 0', async t => {
  const raiz = repositorio(t, {
    'tests/Nueva/Nueva.csproj': '<Project />',
    'tests/Nueva/Program.cs': 'Environment.GetEnvironmentVariable("BERUTI_MYSQL_PURCHASE_TEST_CONNECTION");',
  });
  const { ejecutor } = dotnetFalso(() => ({ salida: 'PLANNED ONLY: no connection.' }));
  const { codigo, salida } = await corrida(raiz, { ejecutor, offline: true });
  assert.equal(codigo, 1);
  assert.match(salida, /Nueva.*usa MySQL.*receta/);
});

test('una corrida que solo imprime el plan no cuenta como aprobada', async t => {
  const raiz = repositorio(t, { 'tests/Plan/Plan.csproj': '<Project />' });
  const { ejecutor } = dotnetFalso(args => (args[0] === 'run' ? { salida: 'PLANNED ONLY: no connection.' } : {}));
  const { codigo, salida } = await corrida(raiz, { ejecutor });
  assert.equal(codigo, 1);
  assert.match(salida, /FALLÓ\s+Plan \(dotnet\)/);
  assert.match(salida, /solo imprimió el plan/);
});

test('un proyecto .NET nuevo como tests/WebCounter se compila y ejecuta sin cambiar la configuración', async t => {
  const raiz = repositorio(t, { 'tests/WebCounter/WebCounter.csproj': '<Project />' });
  const { llamadas, ejecutor } = dotnetFalso();
  const { codigo, salida } = await corrida(raiz, { ejecutor });
  assert.equal(codigo, 0);
  assert.match(salida, /OK\s+WebCounter \(dotnet\)/);
  assert.deepEqual(llamadas.map(l => l.split(' ')[1]), ['build', 'run']);
});

test('una carpeta con .csproj y *.test.mjs corre las dos suites, .NET primero', async t => {
  const raiz = repositorio(t, { 'tests/Doble/Doble.csproj': '<Project />', 'tests/Doble/cli.test.mjs': PASA });
  assert.deepEqual(descubrir(raiz, base).suites.map(s => [s.nombre, Boolean(s.proyecto), s.pruebas.length]), [['Doble', true, 1]]);
  const { llamadas, ejecutor } = dotnetFalso(args => (args[0] === '--test' ? { salida: '# tests 1\n# skipped 0\n' } : {}));
  const { codigo } = await corrida(raiz, { ejecutor });
  assert.equal(codigo, 0);
  assert.equal(llamadas.length, 3);
  assert.match(llamadas[2], /--test .*cli\.test\.mjs/);
});

test('una suite que falla no impide las siguientes, muestra su log y deja la corrida en error', async t => {
  const raiz = repositorio(t, {
    'tests/A/a.test.mjs': "import test from 'node:test';\ntest('rota', () => { throw new Error('MARCA-DE-FALLA'); });\n",
    'tests/B/b.test.mjs': PASA,
  });
  const resumen = join(raiz, 'resumen.md');
  const { codigo, salida } = await corrida(raiz, { env: { GITHUB_ACTIONS: 'true', GITHUB_STEP_SUMMARY: resumen } });
  assert.equal(codigo, 1);
  assert.match(salida, /FALLÓ\s+A \(node\)/);
  assert.match(salida, /OK\s+B \(node\)/);
  assert.match(salida, /::error::.*A \(node\)/);
  assert.match(salida, /::group::[\s\S]*MARCA-DE-FALLA[\s\S]*::endgroup::/);
  assert.match(readFileSync(resumen, 'utf8'), /A \(node\).*FALLÓ[\s\S]*B \(node\).*OK/);
});

test('una suite que no termina se corta por tiempo', async t => {
  const raiz = repositorio(t, {
    'tests/Colgada/a.test.mjs': "import test from 'node:test';\ntest('espera', () => new Promise(r => setTimeout(r, 60000)));\n",
    'tests/Despues/a.test.mjs': PASA,
  });
  const { codigo, salida } = await corrida(raiz, { config: { ...base, limiteMs: 3000 } });
  assert.equal(codigo, 1);
  assert.match(salida, /límite de tiempo/);
  assert.match(salida, /OK\s+Despues \(node\)/);
});

for (const [caso, contenido, mensaje] of [
  ['una prueba omitida', "import test from 'node:test';\ntest('a', { skip: 'sin npm ci' }, () => {});\ntest('b', () => {});\n", /omitidas/],
  ['un grupo omitido', "import { describe, it } from 'node:test';\ndescribe('g', { skip: true }, () => { it('a', () => {}); });\nit('b', () => {});\n", /omitidas/],
  ['un archivo sin pruebas', '// vacío\n', /sin pruebas/],
  ['cero pruebas', "import { describe } from 'node:test';\ndescribe('g', () => {});\n", /sin pruebas/],
]) {
  test(`una suite Node con ${caso} no cuenta como aprobada`, async t => {
    const raiz = repositorio(t, { 'tests/Node/a.test.mjs': contenido });
    const { codigo, salida } = await corrida(raiz);
    assert.equal(codigo, 1);
    assert.match(salida, mensaje);
  });
}

test('--offline no ejecuta las recetas MySQL y lo dice', async t => {
  const raiz = repositorio(t, {
    'tests/Db/Db.csproj': '<Project />',
    'tests/Db/Program.cs': '// --allow-test-db-writes',
  });
  const { llamadas, ejecutor } = dotnetFalso();
  const { codigo, salida } = await corrida(raiz, {
    ejecutor, offline: true, config: { ...base, recetas: { Db: { corridas: [{ base: 'compras', pasos: [] }] } } },
  });
  assert.equal(codigo, 0);
  assert.match(salida, /OMITIDA\s+Db \(MySQL\)/);
  assert.equal(llamadas.length, 1, 'solo compila');
});

test('cada paso MySQL que verifica tiene que informar PASS, y los identificadores pasan al paso siguiente', async t => {
  const raiz = repositorio(t, { 'tests/Db/Db.csproj': '<Project />' });
  const receta = { corridas: [{ base: 'compras', pasos: [
    { args: ['--prepare'], captura: /^(ID_[A-Z]+)=(\S+)\s*$/gm }, { args: ['--run'], comprueba: true },
  ] }] };
  const vistos = [];
  const { ejecutor } = dotnetFalso((args, opciones) => {
    if (args.at(-1) === '--prepare') return { salida: 'ID_UNO=abc\r\n' };
    if (args.at(-1) === '--run') { vistos.push(opciones.env.ID_UNO); return { salida: 'nada' }; }
    return {};
  });
  const bases = [];
  const mysql = { preparar: async () => {}, recrear: async b => { bases.push(b); return { BERUTI: 'x' }; } };
  const { codigo, salida } = await corrida(raiz, { ejecutor, mysql, config: { ...base, recetas: { Db: receta } } });
  assert.equal(codigo, 1);
  assert.deepEqual([bases, vistos], [['compras'], ['abc']]);
  assert.match(salida, /FALLÓ\s+Db \(MySQL\)/);
  assert.match(salida, /ningún PASS/);
});

test('el script de MySQL se niega a correr fuera de GitHub Actions', () => {
  const llamadas = [];
  const ejecutor = async (...args) => { llamadas.push(args); return { codigo: 0, salida: '' }; };
  for (const env of [{}, { GITHUB_ACTIONS: 'false' }]) {
    assert.throws(() => crearMySql({ raiz: repo, env, ejecutor }), /GITHUB_ACTIONS=true/);
  }
  assert.equal(llamadas.length, 0);
});

test('el repositorio real no tiene carpetas sin cubrir, excepciones viejas ni MySQL sin receta', () => {
  const { errores, suites } = descubrir(repo, config);
  assert.deepEqual(errores, []);
  const ejecutadas = new Set(suites.map(s => s.nombre));
  for (const nombre of config.obligatorias) assert.ok(ejecutadas.has(nombre), `${nombre} tiene que ejecutarse`);
  for (const nombre of ['MySqlAbonos', 'MySqlPurchase', 'CounterSales', 'StandingPlaces', 'MySqlPersistence']) {
    assert.ok(config.recetas[nombre], `${nombre} tiene que tener receta`);
  }
});
