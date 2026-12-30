// Ejecuta todas las suites de tests/. Uso: node scripts/ci/run-suites.mjs [--offline]
// Guía: docs/how-to/pruebas-en-ci.md
import { spawn, spawnSync } from 'node:child_process';
import { appendFileSync, existsSync, readdirSync, readFileSync } from 'node:fs';
import { dirname, join, resolve } from 'node:path';
import { fileURLToPath, pathToFileURL } from 'node:url';
import config from './config.mjs';
import { crearMySql } from './mysql.mjs';

const RAIZ = resolve(dirname(fileURLToPath(import.meta.url)), '..', '..');
// Señales de que una suite abre MySQL. En .mjs solo cuentan las variables: MySqlInspection usa MySQL simulado.
const VARIABLES_MYSQL = 'BERR?UTI_MYSQL|GetEnvironmentVariable\\("ConnectionStrings__Berruti"\\)';
const MYSQL_CS = new RegExp(`${VARIABLES_MYSQL}|--allow-test-db-writes|mysql-tests\\.json`);
const MYSQL_MJS = new RegExp(VARIABLES_MYSQL);
const PLAN = /PLANNED ONLY|--plan: solo muestra|for a safe plan/;
// Contenido de tests/ que parece una prueba. Solo se ejecutan los .csproj y *.test.mjs que están en la raíz de cada carpeta.
const PARECE_PRUEBA = /\.(cs|fs|vb)proj$|[._-](test|spec)\.[cm]?[jt]sx?$|^test([._-].*)?\.[cm]?[jt]sx?$|\.(ps1|sh)$/i;
const SE_EJECUTA = /\.csproj$|\.test\.mjs$/;

function archivos(carpeta) {
  return readdirSync(carpeta, { withFileTypes: true })
    .filter(e => !['bin', 'obj', 'fixtures', 'node_modules'].includes(e.name))
    .flatMap(e => (e.isDirectory() ? archivos(join(carpeta, e.name)) : [join(carpeta, e.name)]));
}

/** Recorre tests/ y devuelve las suites a ejecutar y los errores de cobertura. */
export function descubrir(raiz, { offline = {}, recetas = {}, exclusiones = {}, obligatorias = [] }) {
  const tests = join(raiz, 'tests');
  const carpetas = readdirSync(tests, { withFileTypes: true }).filter(e => e.isDirectory()).map(e => e.name).sort();
  const errores = [];
  const suites = [];

  for (const nombre of new Set([...Object.keys(exclusiones), ...Object.keys(recetas), ...Object.keys(offline)])) {
    if (!carpetas.includes(nombre)) errores.push(`tests/${nombre}: figura en scripts/ci/config.mjs pero no existe.`);
  }
  for (const nombre of obligatorias) {
    if (!carpetas.includes(nombre)) errores.push(`tests/${nombre}: es una suite obligatoria y no existe.`);
    if (Object.hasOwn(exclusiones, nombre)) errores.push(`tests/${nombre}: es obligatoria, no se puede excluir.`);
  }

  for (const e of readdirSync(tests, { withFileTypes: true })) {
    if (!e.isDirectory() && PARECE_PRUEBA.test(e.name)) errores.push(`tests/${e.name}: está suelta en tests/ y no se ejecuta.`);
  }

  for (const nombre of carpetas) {
    const obligatoria = obligatorias.includes(nombre);
    if (Object.hasOwn(exclusiones, nombre) && !obligatoria) {
      if (!String(exclusiones[nombre] ?? '').trim()) errores.push(`tests/${nombre}: está excluida sin motivo.`);
      continue;
    }
    const carpeta = join(tests, nombre);
    const todos = archivos(carpeta);
    for (const f of todos) {
      const archivo = f.slice(carpeta.length + 1).replaceAll('\\', '/');
      if (PARECE_PRUEBA.test(archivo.split('/').at(-1)) && (archivo.includes('/') || !SE_EJECUTA.test(archivo))) {
        errores.push(`tests/${nombre}/${archivo}: parece una prueba y no se ejecutaría.`);
      }
    }
    const contenido = readdirSync(carpeta).sort();
    const proyectos = contenido.filter(f => f.endsWith('.csproj'));
    const pruebas = contenido.filter(f => f.endsWith('.test.mjs')).map(f => join(carpeta, f));
    if (proyectos.length > 1) errores.push(`tests/${nombre}: tiene más de un .csproj.`);
    if (!proyectos.length && !pruebas.length) {
      errores.push(`tests/${nombre}: no se ejecuta ni está excluida (se espera un .csproj o archivos *.test.mjs).`);
      continue;
    }
    const usaMySql = todos.some(f =>
      (f.endsWith('.cs') && MYSQL_CS.test(readFileSync(f, 'utf8'))) || (f.endsWith('.mjs') && MYSQL_MJS.test(readFileSync(f, 'utf8'))));
    const receta = recetas[nombre];
    if (usaMySql && !receta) errores.push(`tests/${nombre}: usa MySQL y no tiene receta en scripts/ci/config.mjs.`);
    // Sin receta, una suite que abre MySQL no se ejecuta a ciegas: solo quedan sus modos offline declarados.
    const modos = offline[nombre] ?? (receta || usaMySql ? [] : [[]]);
    if (!proyectos.length) {
      if (receta || Object.hasOwn(offline, nombre)) errores.push(`tests/${nombre}: tiene receta o modos offline pero no un .csproj; se ignorarían.`);
    } else if (receta) {
      const corridas = receta.corridas ?? [];
      // `suite` ejecuta otro proyecto para preparar datos: la receta tiene que comprobar además el propio.
      if (!corridas.length || corridas.some(c => !c.pasos?.some(p => p.comprueba))
        || !corridas.some(c => c.pasos.some(p => p.comprueba && !p.suite))) {
        errores.push(`tests/${nombre}: cada corrida de la receta necesita un paso con comprueba: true, y alguno sobre la propia suite.`);
      }
    } else if (!modos.length && !usaMySql) {
      errores.push(`tests/${nombre}: no tiene modos offline ni receta, así que no se ejecutaría.`);
    }
    suites.push({ nombre, proyecto: proyectos.length ? join(carpeta, proyectos[0]) : null, pruebas, receta, modos });
  }
  return { suites, errores };
}

function matar(proceso) {
  if (process.platform === 'win32') spawnSync('taskkill', ['/pid', String(proceso.pid), '/T', '/F'], { windowsHide: true });
  else {
    try { process.kill(-proceso.pid, 'SIGKILL'); } catch { proceso.kill('SIGKILL'); }
  }
}

/** Ejecuta un comando, junta stdout y stderr, y corta el árbol de procesos al vencer el límite. */
export function ejecutarProceso(comando, args, { cwd, env, limiteMs, entrada }) {
  return new Promise(terminar => {
    const partes = [];
    let vencido = false;
    let listo = false;
    const hijo = spawn(comando, args, { cwd, env, windowsHide: true, detached: process.platform !== 'win32' });
    const cerrar = codigo => {
      if (listo) return;
      listo = true;
      clearTimeout(reloj);
      hijo.stdout.destroy();
      hijo.stderr.destroy();
      terminar({ codigo, salida: Buffer.concat(partes).toString('utf8'), vencido });
    };
    const reloj = setTimeout(() => { vencido = true; matar(hijo); }, limiteMs);
    hijo.stdout.on('data', d => partes.push(d));
    hijo.stderr.on('data', d => partes.push(d));
    hijo.on('error', error => { partes.push(Buffer.from(String(error))); cerrar(127); });
    hijo.on('close', codigo => cerrar(codigo ?? 1));
    // Los servidores de compilación pueden heredar las tuberías y no cerrarlas nunca.
    hijo.on('exit', codigo => setTimeout(() => cerrar(codigo ?? 1), 2000).unref());
    hijo.stdin.on('error', () => {});
    hijo.stdin.end(entrada ?? '');
  });
}

function motivoNode(salida, rutas) {
  const cuenta = clave => Number(new RegExp(`^# ${clave} (\\d+)`, 'm').exec(salida)?.[1] ?? NaN);
  if (cuenta('skipped') !== 0 || cuenta('todo') > 0 || /^\s*(not )?ok .* # (SKIP|TODO)/m.test(salida)) return 'hay pruebas omitidas o pendientes';
  // Un archivo sin pruebas figura como una prueba con su propia ruta como nombre (en TAP, con \ y # escapados).
  const vacio = [...salida.matchAll(/^ok \d+ - (.*?)\r?$/gm)].some(([, n]) => rutas.includes(n.replace(/\\([\\#])/g, '$1')));
  if (!(cuenta('tests') > 0) || vacio) return 'hay archivos sin pruebas';
  return null;
}

export async function correr({ raiz = RAIZ, config: cfg = config, offline = false, env = process.env,
  escribir = console.log, ejecutor = ejecutarProceso, mysql } = {}) {
  const { suites, errores } = descubrir(raiz, cfg);
  const enActions = env.GITHUB_ACTIONS === 'true';
  const entorno = { ...process.env, ...env, DOTNET_NOLOGO: '1', MSBUILDDISABLENODEREUSE: '1', DOTNET_CLI_USE_MSBUILD_SERVER: '0' };
  // Si no se borra, un `node --test` hijo de otro `node --test` cambia su salida.
  delete entorno.NODE_TEST_CONTEXT;
  const lanzar = (comando, args, extra = {}, limiteMs = cfg.limiteMs) =>
    ejecutor(comando, args, { cwd: raiz, env: { ...entorno, ...extra }, limiteMs });
  const resultados = [];
  // El resumen se escribe de a una fila: si el job se corta, queda lo que ya terminó.
  const resumir = linea => { if (env.GITHUB_STEP_SUMMARY) appendFileSync(env.GITHUB_STEP_SUMMARY, `${linea}\n`); };
  const anotar = r => {
    resultados.push(r);
    resumir(`| ${r.nombre} (${r.tipo}) | ${r.estado}${r.estado === 'FALLÓ' ? `: ${r.motivo.replaceAll('|', '\\|')}` : ''} | ${r.segundos} |`);
  };

  for (const error of errores) escribir(enActions ? `::error::${error}` : `ERROR: ${error}`);
  resumir(['## Suites', '', ...errores.map(e => `- Error de cobertura: ${e}`), '', '| Suite | Resultado | Segundos |', '| --- | --- | --- |'].join('\n'));

  async function suite(nombre, tipo, trabajo) {
    const inicio = Date.now();
    const log = [];
    // Cada paso agrega su salida al log de la suite y lanza si el proceso falló. El límite de tiempo es de toda la suite.
    const paso = async (titulo, comando, args, extra) => {
      const resto = inicio + cfg.limiteMs - Date.now();
      const vencida = `superó el límite de tiempo de ${cfg.limiteMs / 1000} s en: ${titulo}`;
      if (resto <= 0) throw new Error(vencida);
      const r = await lanzar(comando, args, extra, resto);
      log.push(`$ ${titulo}`, r.salida.trimEnd());
      if (r.vencido) throw new Error(vencida);
      if (r.codigo !== 0) throw new Error(`código de salida ${r.codigo} en: ${titulo}`);
      return r.salida;
    };
    let motivo = null;
    try { await trabajo(paso); } catch (error) { motivo = error.message; }
    const segundos = ((Date.now() - inicio) / 1000).toFixed(1);
    anotar({ nombre, tipo, estado: motivo ? 'FALLÓ' : 'OK', segundos, motivo });
    escribir(`${motivo ? 'FALLÓ' : 'OK   '}  ${nombre} (${tipo})  ${segundos} s${motivo ? `: ${motivo}` : ''}`);
    if (!motivo) return;
    if (enActions) escribir(`::error::${nombre} (${tipo}): ${motivo}\n::group::Log de ${nombre} (${tipo})`);
    escribir(log.join('\n').split('\n').slice(-1500).join('\n'));
    if (enActions) escribir('::endgroup::');
  }

  const nombreRelativo = proyecto => proyecto.slice(raiz.length + 1).replaceAll('\\', '/');
  const porNombre = new Map(suites.map(s => [s.nombre, s]));
  const correrProyecto = async (paso, nombre, args, extra) => {
    const proyecto = porNombre.get(nombre)?.proyecto;
    if (!proyecto) throw new Error(`no hay un proyecto .NET en tests/${nombre}`);
    const salida = await paso(`${nombre} ${args.join(' ')}`.trim(), 'dotnet',
      ['run', '--no-build', '--no-launch-profile', '--project', nombreRelativo(proyecto), '--', ...args], extra);
    if (!salida.trim()) throw new Error(`${nombre} terminó sin salida`);
    if (PLAN.test(salida)) throw new Error(`${nombre} solo imprimió el plan`);
    return salida;
  };

  // Primero se compila todo (Debug): las recetas y algunas suites Node usan las DLL de otros proyectos.
  const rotas = new Set();
  for (const s of suites.filter(x => x.proyecto)) {
    const r = await lanzar('dotnet', ['build', nombreRelativo(s.proyecto)]);
    if (r.codigo !== 0 || r.vencido) {
      rotas.add(s.nombre);
      await suite(s.nombre, 'compilación', async () => {
        escribir(r.salida);
        throw new Error(r.vencido ? 'la compilación superó el límite de tiempo' : `la compilación terminó con ${r.codigo}`);
      });
    }
  }

  for (const s of suites.filter(x => x.proyecto && x.modos.length && !rotas.has(x.nombre))) {
    await suite(s.nombre, 'dotnet', async paso => {
      // Todos los modos corren aunque uno falle.
      const fallas = [];
      for (const args of s.modos) await correrProyecto(paso, s.nombre, args).catch(e => fallas.push(e.message));
      if (fallas.length) throw new Error(fallas.join('; '));
    });
  }

  for (const s of suites.filter(x => x.pruebas.length)) {
    await suite(s.nombre, 'node', async paso => {
      const salida = await paso(`node --test tests/${s.nombre}`, process.execPath, ['--test', '--test-reporter=tap', ...s.pruebas]);
      const motivo = motivoNode(salida, s.pruebas);
      if (motivo) throw new Error(motivo);
    });
  }

  const conReceta = suites.filter(x => x.receta);
  if (offline) {
    for (const s of conReceta) {
      anotar({ nombre: s.nombre, tipo: 'MySQL', estado: 'OMITIDA', segundos: '0', motivo: '--offline' });
      escribir(`OMITIDA  ${s.nombre} (MySQL)  --offline`);
    }
  } else if (conReceta.length) {
    let base = mysql;
    let fallaBase = null;
    try {
      base ??= crearMySql({ raiz, env: entorno, ejecutor, escribir });
      await base.preparar();
    } catch (error) { fallaBase = error.message; }
    for (const s of conReceta) {
      await suite(s.nombre, 'MySQL', async paso => {
        if (fallaBase) throw new Error(fallaBase);
        const fallas = [];
        for (const corrida of s.receta.corridas) {
          try {
            const variables = { ...await base.recrear(corrida.base) };
            for (const p of corrida.pasos) {
              if (p.esquema) await base.esquema(paso, variables);
              else if (p.semilla) await base.semilla(paso, p.semilla);
              else {
                const salida = await correrProyecto(paso, p.suite ?? s.nombre, p.args, variables);
                if (p.comprueba && !/\bPASS\b/.test(salida)) throw new Error(`ningún PASS en: ${p.suite ?? s.nombre} ${p.args.join(' ')}`);
                if (p.captura) {
                  const capturas = [...salida.matchAll(p.captura)];
                  if (!capturas.length) throw new Error(`no se encontraron los identificadores que imprime ${p.suite ?? s.nombre}`);
                  for (const [, clave, valor] of capturas) variables[clave] = valor;
                }
              }
            }
          } catch (error) { fallas.push(error.message); }
          finally { await base.limpiar?.(); }
        }
        if (fallas.length) throw new Error(fallas.join('; '));
      });
    }
  }

  const fallidas = resultados.filter(r => r.estado === 'FALLÓ');
  const omitidas = resultados.filter(r => r.estado === 'OMITIDA');
  const total = `${resultados.length - fallidas.length - omitidas.length} OK, ${fallidas.length} fallidas, ${omitidas.length} omitidas, ${errores.length} errores de cobertura.`;
  escribir(`\n${total}`);
  for (const f of fallidas) escribir(`  FALLÓ  ${f.nombre} (${f.tipo}): ${f.motivo}`);
  resumir(`\n${total}`);
  return fallidas.length || errores.length ? 1 : 0;
}

if (process.argv[1] && existsSync(process.argv[1]) && import.meta.url === pathToFileURL(resolve(process.argv[1])).href) {
  const args = process.argv.slice(2);
  if (args.some(a => a !== '--offline')) {
    console.error('Uso: node scripts/ci/run-suites.mjs [--offline]');
    process.exitCode = 2;
  } else process.exitCode = await correr({ offline: args.includes('--offline') });
}
