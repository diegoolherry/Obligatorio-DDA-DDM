// Qué se ejecuta se descubre recorriendo tests/. Acá van solo las excepciones: argumentos, recetas MySQL y exclusiones.
// Guía: docs/how-to/pruebas-en-ci.md

const PREPARAR = ['--prepare', '--allow-test-db-writes'];
const MIGRAR = ['--migrate', '--allow-test-db-writes'];
const EJECUTAR = ['--run', '--allow-test-db-writes'];

// Deja la base de compras vacía migrada y sembrada, y pasa a los pasos siguientes los identificadores que imprime.
const fixtureCompras = { suite: 'MySqlPurchase', args: PREPARAR, captura: /^(BERUTI_MYSQL_PURCHASE_TEST_[A-Z_]+)=(\S+)\s*$/gm };
// `comprueba`: el paso ejecuta verificaciones y tiene que informar al menos un PASS.
const ejecutar = { args: EJECUTAR, comprueba: true };
const compras = (...pasos) => ({ corridas: [{ base: 'compras', pasos }] });
const cuentas = (semilla, modo) => ({
  base: 'cuentas',
  pasos: [{ esquema: true }, { semilla }, { args: [modo], comprueba: true }],
});

export default {
  // Suites que no usan `[[]]` (una corrida sin argumentos). Las que tienen receta MySQL corren solo esto fuera de ella.
  offline: {
    AuthenticationSessions: [['--unit'], ['--purchase-configuration-unit']],
    DemoAdministratorPreparation: [['--unit']],
    MySqlPersistence: [['--unit']],
  },

  // Cada corrida empieza con su base recién creada. `suite` usa otro proyecto de tests/; por defecto, el de la receta.
  recetas: {
    CounterAuthorization: compras({ args: MIGRAR, comprueba: true }, ejecutar),
    CounterSales: compras({ args: MIGRAR, comprueba: true }, ejecutar),
    // --migrate siembra filas con id fijo sin mover los contadores: --run necesita su propia base preparada.
    StandingPlaces: {
      corridas: [
        { base: 'compras', pasos: [{ args: MIGRAR, comprueba: true }] },
        { base: 'compras', pasos: [fixtureCompras, ejecutar] },
      ],
    },
    MySqlPurchase: compras(fixtureCompras, ejecutar),
    MySqlAbonos: compras(fixtureCompras, { args: PREPARAR }, ejecutar),
    // Necesita todos los roles: la corrida de CounterAuthorization los crea (docs/how-to/purchase-test-checks.md).
    MySqlAdministration: compras(fixtureCompras, { suite: 'CounterAuthorization', ...ejecutar }, { args: PREPARAR }, ejecutar),
    MySqlVehicles: compras(fixtureCompras, { args: PREPARAR }, ejecutar),
    MySqlTicketValidation: compras(fixtureCompras, ejecutar),
    MySqlPersistence: {
      corridas: [
        cuentas('seed-auth-tests-normal.sql', '--mysql'),
        cuentas('seed-auth-tests-boundary.sql', '--mysql-boundary'),
      ],
    },
  },

  exclusiones: {
    ApiLocalEnv: 'Necesita Windows PowerShell (powershell.exe, ComSpec y salida CRLF).',
    LocalMigrationDiagnostics: 'Necesita Windows PowerShell (powershell.exe, ComSpec y salida CRLF).',
  },

  // Autorización, pagos, QR, abonos y concurrencia: no se pueden excluir ni borrar sin cambiar esta lista.
  obligatorias: [
    'AbonoAssignment', 'AbonoValidation', 'AdministrativeRoles', 'AuthenticationContracts', 'AuthenticationSessions',
    'CounterAuthorization', 'CounterSales', 'MobileAbonos', 'MobileAuthentication', 'MobilePurchase',
    'MobileTicketValidation', 'MobileTickets', 'MySqlAbonos', 'MySqlAdministration', 'MySqlPersistence',
    'MySqlPurchase', 'MySqlTicketValidation', 'MySqlVehicles', 'PassengerPurchases', 'PaymentContracts',
    'PurchaseHoldSchema', 'PurchaseHolds', 'StandingPlaces', 'TicketValidation', 'WebAbonos',
    'WebAuthentication', 'WebPurchase',
  ],

  limiteMs: 10 * 60 * 1000,
};
