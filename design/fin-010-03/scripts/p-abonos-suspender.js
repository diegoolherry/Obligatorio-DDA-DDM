// W14 · Suspender y reactivar el conjunto entero: confirmaciones con los abonos afectados, fallo, espera y resultado confirmado
const { root, main } = DeskPage("W14-abonos-suspender-reactivar", 16800, "abonos", "admin");
Title(main, "Suspender y reactivar", "Suspender y reactivar afectan al conjunto entero. Cada acción pide confirmación y el estado solo cambia cuando el sistema responde.");
const row = H(main, { gap: 24, alignItems: "start" });
function Caja(titulo) {
  const c = V(row, { name: titulo, gap: 16 });
  T(c, titulo, { s: 14, w: 700, c: "ink-500", fill: true, lh: 1.2 });
  return c;
}
// Tarjeta del conjunto: pasajero, mes y los abonos afectados con su estado y saldo
function ConjuntoCard(p, estado) {
  const c = Card(p, { name: "Conjunto afectado", gap: 12, padding: 16 });
  const h = H(c, { gap: 8 });
  T(h, "Valentina Núñez", { s: 15, w: 700, lh: 1.3, fill: true }); Tag(h, "Noviembre 2026", "a");
  T(c, "Abonos del conjunto (2)", { s: 13, w: 700, c: "ink-500", lh: 1.2, fill: true });
  [[TR1[0], TR1[1], 8], [TR2[0], TR2[1], 20]].forEach((f, i) => {
    Sep(c);
    const r = H(c, { name: "Abono afectado " + f[0] + " a " + f[1], gap: 12, height: 48 });
    Tramo(r, f[0], f[1], { s: 16 });
    T(r, f[2] + " de 20", { s: 14, c: "ink-700", lh: 1.3, width: 72 });
    AbBadge(r, estado);
  });
  return c;
}
const L = Caja("Suspender un conjunto activo");
ConjuntoCard(L, "Activo");
const cf = H(L, { name: "Confirmar suspensión del conjunto", alignItems: "start", padding: 20, gap: 16, cornerRadius: 12, fill: F("warning-100") });
IC(cf, "triangle-alert", 24, "warning-800");
const cc = V(cf, { gap: 12 });
T(cc, "Suspender pendiente", { s: 16, w: 700, c: "warning-800", fill: true, lh: 1.3 });
T(cc, "¿Confirmás suspender el conjunto entero de Valentina Núñez (Noviembre 2026)? Se suspenden los 2 abonos: Ombúes a Radial de Conchillas y Radial de Conchillas a Colonia. El cobrador los rechaza hasta que reactives el conjunto. Los saldos (8 y 20 de 20) se conservan.", { s: 14, c: "warning-800", fill: true, lh: 1.4 });
const bb = H(cc, { gap: 12 });
Btn(bb, "Suspender conjunto", { v: "destructive", width: 220, icon: "pause" });
Btn(bb, "Cancelar", { v: "secondary", width: 140 });
StateBox(L, "error", "No se pudo suspender el conjunto", "No se recibió confirmación. Los 2 abonos siguen figurando como Activo: consultá la lista antes de reintentar.", "Reintentar");
const R = Caja("Reactivar un conjunto suspendido");
ConjuntoCard(R, "Suspendido");
const cr = H(R, { name: "Confirmar reactivación del conjunto", alignItems: "start", padding: 20, gap: 16, cornerRadius: 12, fill: F("info-100") });
IC(cr, "info", 24, "info-700");
const cq = V(cr, { gap: 12 });
T(cq, "Reactivar pendiente", { s: 16, w: 700, c: "info-700", fill: true, lh: 1.3 });
T(cq, "¿Confirmás reactivar el conjunto entero de Valentina Núñez (Noviembre 2026)? Se reactivan los 2 abonos: vuelven a validarse con sus saldos actuales (8 y 20 de 20) y su vigencia hasta el 30/11/2026.", { s: 14, c: "info-700", fill: true, lh: 1.4 });
const b2 = H(cq, { gap: 12 });
Btn(b2, "Reactivar conjunto", { width: 220, icon: "play" });
Btn(b2, "Cancelar", { v: "secondary", width: 140 });
T(R, "Resultado confirmado por el sistema", { s: 14, w: 700, c: "ink-500", fill: true, lh: 1.2 });
StateBox(R, "ok", "Conjunto reactivado.", "Los 2 abonos de Valentina Núñez figuran como Activo, con 8 y 20 de 20 unidades.");
StateBox(R, "load", "Reactivando…", "Esperando la confirmación del sistema. El estado de los abonos no cambia hasta recibirla.");
Footer(root, false);
