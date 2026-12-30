// Bases MySQL descartables para las suites de integración. BORRA bases: solo corre en GitHub Actions.
import { randomBytes } from 'node:crypto';
import { mkdirSync, readFileSync, rmSync, writeFileSync } from 'node:fs';
import { join } from 'node:path';

// Nombres y cuentas que exigen ConfiguracionAutenticacion.ValidarConexion y las propias suites.
const BASES = {
  compras: { base: 'berruticomprastests', usuario: 'berruti_purchase_test' },
  cuentas: { base: 'berrutiauthtests', usuario: 'berruti_test' },
};
const PERMISOS = 'SELECT, INSERT, UPDATE, DELETE, CREATE, DROP, ALTER, INDEX, REFERENCES, TRIGGER, LOCK TABLES';
const API = 'src/Api/API-Berruti/API-Berruti/API-Berruti.csproj';

export function crearMySql({ raiz, env, ejecutor, escribir = console.log }) {
  if (env.GITHUB_ACTIONS !== 'true') {
    throw new Error('las suites MySQL borran y crean bases: solo corren con GITHUB_ACTIONS=true (en tu máquina usá --offline).');
  }
  const puerto = env.CI_MYSQL_PORT || '3306';
  const claves = {};
  // Claves descartables, generadas en cada corrida y ocultas en el log.
  for (const tipo of Object.keys(BASES)) claves[tipo] = `Ci1-${randomBytes(18).toString('hex')}`;
  const demo = `Ci1-${randomBytes(18).toString('hex')}`;
  for (const valor of [...Object.values(claves), demo]) escribir(`::add-mask::${valor}`);
  // Archivo privado que lee MySqlPersistence.
  const privado = join(raiz, '.local', 'mysql-tests.json');
  let escrito = false;

  async function sql(texto, base) {
    const r = await ejecutor(env.CI_MYSQL_CLIENT || 'mysql',
      ['--protocol=TCP', '--host=127.0.0.1', `--port=${puerto}`, '--user=root', '--batch', ...(base ? [base] : [])],
      { cwd: raiz, env: { ...env, MYSQL_PWD: env.CI_MYSQL_ADMIN_PASSWORD ?? '' }, limiteMs: 60_000, entrada: texto });
    if (r.codigo !== 0 || r.vencido) throw new Error(`MySQL (administrador) falló: ${r.salida.trim().slice(-400)}`);
  }

  const cadena = tipo => `Server=localhost;Port=${puerto};Database=${BASES[tipo].base};User ID=${BASES[tipo].usuario};Password=${claves[tipo]}`;

  return {
    async preparar() {
      // Con el log binario activo, crear los triggers que usan las suites exige esta opción.
      await sql('SET GLOBAL log_bin_trust_function_creators = 1;');
      for (const [tipo, { usuario }] of Object.entries(BASES)) {
        await sql(`CREATE USER IF NOT EXISTS '${usuario}'@'localhost' IDENTIFIED BY '${claves[tipo]}';
ALTER USER '${usuario}'@'localhost' IDENTIFIED BY '${claves[tipo]}';`);
      }
    },

    /** Deja la base vacía y devuelve las variables de entorno de la corrida. */
    async recrear(tipo) {
      const { base, usuario } = BASES[tipo];
      await sql(`DROP DATABASE IF EXISTS \`${base}\`; CREATE DATABASE \`${base}\`;
GRANT ${PERMISOS} ON \`${base}\`.* TO '${usuario}'@'localhost';`);
      if (tipo === 'compras') return { BERUTI_MYSQL_PURCHASE_TEST_CONNECTION: cadena(tipo), DemoSeed__Contrasena: demo };
      mkdirSync(join(raiz, '.local'), { recursive: true });
      // 'wx': nunca pisa un archivo que ya estuviera.
      writeFileSync(privado, JSON.stringify({ Server: 'localhost', Port: Number(puerto), Database: base, User: usuario, Password: claves[tipo] }), { flag: 'wx' });
      escrito = true;
      return {};
    },

    /** Esquema de cuentas con las migraciones de EF, por el mismo camino que scripts/reset-local-db.ps1. */
    async esquema(paso) {
      await paso('API --reset-local (AuthenticationTests)', 'dotnet', ['run', '--project', API, '--no-launch-profile', '--', '--reset-local'],
        { ASPNETCORE_ENVIRONMENT: 'AuthenticationTests', ConnectionStrings__Berruti: cadena('cuentas') });
    },

    /** Deja los contadores exactamente como los pide la suite, con las semillas versionadas. */
    async semilla(_paso, archivo) {
      await sql(`DELETE FROM contador_entidad;\n${readFileSync(join(raiz, 'scripts', 'database', archivo), 'utf8')}`, BASES.cuentas.base);
    },

    async limpiar() {
      if (escrito) rmSync(privado, { force: true });
      escrito = false;
    },
  };
}
