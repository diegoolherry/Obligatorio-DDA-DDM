// Helpers MVP-006 (abonos). Se concatenan con run.sh <pagina> <script> abonos-common.js
// Navegación: «Abonos» (administrador) y «Mis abonos» (pasajero); no cambia los marcos W00 a W09.
NAVL.abonos = "Abonos"; NAVL.misabonos = "Mis abonos";
function navItems(auth) {
  const a = ["inicio", "buscar", "horarios"];
  if (auth === "pasajero" || auth === "admin") a.push("ubic");
  if (auth === "pasajero") a.push("misabonos");
  if (auth === "admin") { a.push("admin"); a.push("abonos"); }
  return a;
}
// Estado de abono: texto + icono + color
const AB_ST = {
  Activo: ["circle-check", "success-100", "success-700"],
  Agotado: ["circle-off", "warning-100", "warning-800"],
  Vencido: ["calendar-x", "error-100", "error-700"],
  Suspendido: ["pause", "surface-100", "ink-700"],
};
function AbBadge(p, st) {
  const [ic, bg, fg] = AB_ST[st];
  const b = H(p, { role: "badge", name: "Estado " + st, width: "fit_content", height: 28, padding: [0, 10], gap: 6, cornerRadius: 14, fill: F(bg), justifyContent: "center", stroke: st === "Suspendido" ? ST("border-200", 1) : undefined });
  IC(b, ic, 16, fg); T(b, st, { s: 13, w: 700, c: fg, lh: 1.2 });
  return b;
}
function TextBtn(p, label, icon, color, o = {}) {
  const e = H(p, Object.assign({ type: "rectangle", role: "button", name: "Boton " + label, width: "fit_content", height: 44, padding: [0, 12], gap: 6, cornerRadius: 12, justifyContent: "center" }, o));
  IC(e, icon, 18, color); T(e, label, { s: 15, w: 700, c: color, lh: 1.2 });
  return e;
}
// Tramo: Origen → Destino
function Tramo(p, a, b, o = {}) {
  const r = H(p, { name: "Tramo " + a + " a " + b, gap: 8, width: o.width || "fill_container" });
  T(r, a, { s: o.s || 16, w: 600, lh: 1.3 });
  IC(r, "arrow-right", 18, "ink-700");
  T(r, b, { s: o.s || 16, w: 600, lh: 1.3 });
  return r;
}
// Saldo con barra
function Saldo(p, rest, tot, o = {}) {
  const g = V(p, { name: "Saldo " + rest + " de " + tot, gap: 6, width: o.width || "fill_container" });
  const t = H(g, { gap: 6, alignItems: "end" });
  T(t, String(rest), { s: o.big || 16, w: 800, lh: 1.1 });
  T(t, "de " + tot + " unidades", { s: o.small || 14, c: "ink-700", lh: 1.3 });
  const bar = H(g, { name: "Barra de saldo", height: 8, cornerRadius: 4, fill: F("surface-100"), alignItems: "start", gap: 0 });
  if (rest > 0) I(bar, { type: "rectangle", name: "Saldo restante", width: Math.max(8, Math.round((o.barW || 120) * rest / tot)), height: 8, cornerRadius: 4, fill: F("ink-900") });
  return g;
}
// Datos de la maqueta (de ejemplo): fecha vie 13/11/2026
const TR1 = ["Ombúes", "Radial de Conchillas"], TR2 = ["Radial de Conchillas", "Colonia"];
// Vista previa: un abono por tramo del itinerario (aún no creados)
function PreviewAbono(p, n, a, b, vig, uni) {
  const c = V(p, { name: "Vista previa abono " + n, padding: 16, gap: 8, cornerRadius: 12, fill: F("surface-50"), stroke: ST("border-200", 1) });
  const t = H(c, { gap: 8 });
  T(t, "Abono " + n, { s: 13, w: 700, c: "ink-500", lh: 1.2, fill: true });
  Tag(t, "Sin crear", "w");
  Tramo(c, a, b, { s: 17 });
  const m = H(c, { gap: 24, alignItems: "start" });
  const v = V(m, { gap: 2, width: "fill_container" }); T(v, "Vigencia", { s: 12, w: 600, c: "ink-500" }); T(v, vig, { s: 15, w: 600 });
  const u = V(m, { gap: 2, width: "fill_container" }); T(u, "Unidades iniciales", { s: 12, w: 600, c: "ink-500" }); T(u, uni, { s: 15, w: 600 });
  return c;
}
function TransbordoNota(p, text) {
  const tr = H(p, { gap: 8, padding: [8, 12], cornerRadius: 8, fill: F("accent-100"), name: "Transbordo" });
  IC(tr, "repeat", 16, "accent-700"); T(tr, text, { s: 14, w: 500, c: "accent-700", fill: true, lh: 1.3 });
  return tr;
}
