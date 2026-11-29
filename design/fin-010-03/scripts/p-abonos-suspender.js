// W14 · Suspender y reactivar un abono: confirmaciones, resultado confirmado y fallo
const { root, main } = DeskPage("W14-abonos-suspender-reactivar", 16800, "abonos", "admin");
Title(main, "Suspender y reactivar", "Cada acción pide confirmación y el estado solo cambia cuando el sistema responde.");
const row = H(main, { gap: 24, alignItems: "start" });
function Caja(titulo, nota) {
  const c = V(row, { name: titulo, gap: 16 });
  T(c, titulo, { s: 14, w: 700, c: "ink-500", fill: true, lh: 1.2 });
  return c;
}
function Fila(p, estado, rest, boton) {
  const c = Card(p, { name: "Abono afectado", gap: 12, padding: 16 });
  T(c, "Valentina Núñez", { s: 15, w: 700, lh: 1.3, fill: true });
  Tramo(c, TR1[0], TR1[1], { s: 17 });
  const m = H(c, { gap: 16 });
  T(m, "Noviembre 2026", { s: 14, c: "ink-700", lh: 1.3 });
  AbBadge(m, estado);
  Saldo(c, rest, 20, { big: 18, barW: 400 });
  return c;
}
const L = Caja("Suspender un abono activo");
Fila(L, "Activo", 8);
const cf = H(L, { name: "Confirmar suspensión", alignItems: "start", padding: 20, gap: 16, cornerRadius: 12, fill: F("warning-100") });
IC(cf, "triangle-alert", 24, "warning-800");
const cc = V(cf, { gap: 12 });
T(cc, "Suspender pendiente", { s: 16, w: 700, c: "warning-800", fill: true, lh: 1.3 });
T(cc, "¿Confirmás suspender el abono Ombúes a Radial de Conchillas de Valentina Núñez? Mientras esté suspendido, el cobrador lo rechaza. El saldo (8 de 20) se conserva y los demás abonos del conjunto no cambian.", { s: 14, c: "warning-800", fill: true, lh: 1.4 });
const bb = H(cc, { gap: 12 });
Btn(bb, "Suspender abono", { v: "destructive", width: 200, icon: "pause" });
Btn(bb, "Cancelar", { v: "secondary", width: 140 });
StateBox(L, "error", "No se pudo suspender el abono", "No se recibió confirmación. El abono sigue figurando como Activo: consultá la lista antes de reintentar.", "Reintentar");
const R = Caja("Reactivar un abono suspendido");
Fila(R, "Suspendido", 8);
const cr = H(R, { name: "Confirmar reactivación", alignItems: "start", padding: 20, gap: 16, cornerRadius: 12, fill: F("info-100") });
IC(cr, "info", 24, "info-700");
const cq = V(cr, { gap: 12 });
T(cq, "Reactivar pendiente", { s: 16, w: 700, c: "info-700", fill: true, lh: 1.3 });
T(cq, "¿Confirmás reactivar el abono Ombúes a Radial de Conchillas de Valentina Núñez? Volverá a validarse con su saldo actual (8 de 20) y su vigencia de Noviembre 2026.", { s: 14, c: "info-700", fill: true, lh: 1.4 });
const b2 = H(cq, { gap: 12 });
Btn(b2, "Reactivar abono", { width: 200, icon: "play" });
Btn(b2, "Cancelar", { v: "secondary", width: 140 });
T(R, "Resultado confirmado por el sistema", { s: 14, w: 700, c: "ink-500", fill: true, lh: 1.2 });
StateBox(R, "ok", "Abono reactivado.", "Ombúes a Radial de Conchillas figura como Activo con 8 de 20 unidades.");
StateBox(R, "load", "Reactivando…", "Esperando la confirmación del sistema. El estado no cambia hasta recibirla.");
Footer(root, false);
