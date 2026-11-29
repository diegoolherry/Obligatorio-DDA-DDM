// Pantallas 28-40 (MVP-006): Mis abonos (lista, carga, vacío, error, agotado/suspendido), detalle con QR por tramo
// (activo, agotado, suspendido) y resultados del cobrador al escanear un abono en «Validar».
// Un abono por tramo del itinerario; vigencia = mes calendario; el saldo solo cambia tras la confirmación remota.
const DX = 455, DY = 900;
function title(b, t, sub) { const g = V(b, { gap: 4 }); T(g, t, { s: 24, w: 700, lh: 1.2, fill: true }); if (sub) T(g, sub, { s: 14, c: "ink-500", fill: true }); return g; }
function kv(p, k, v) { const g = V(p, { width: "fill_container", gap: 2 }); T(g, k, { s: 12, w: 600, c: "ink-500" }); T(g, v, { s: 15, w: 600, fill: true, lh: 1.3 }); return g; }
const pos = (i) => [((i + 3) % 5) * DX, (2 + Math.floor((i + 3) / 5)) * DY]; // pos(14) = M28

const MES = "Noviembre 2026 (01/11 – 30/11)";
const P1 = { a: "Ombúes de Lavalle", b: "Radial" }, P2 = { a: "Radial", b: "Colonia" };

// Barra de saldo (solo decorativa: el número y el texto llevan el significado)
function SaldoBar(p, rest, ini, color) {
  const w = 311; // ancho real de la pista: 375 − 2×16 (pantalla) − 2×16 (tarjeta)
  const bar = I(p, { type: "frame", name: "Barra de saldo", layout: "none", width: "fill_container", height: 8, cornerRadius: 4, fill: F("surface-100"), clipContent: true });
  if (rest > 0) I(bar, { type: "rectangle", name: "Saldo restante", x: 0, y: 0, width: Math.max(8, Math.round(w * rest / ini)), height: 8, cornerRadius: 4, fill: F(color) });
  return bar;
}
const ST_COLOR = { activo: "success-700", agotado: "ink-500", suspendido: "warning-800", vencido: "error-700" };

function AbonoCard(p, d) {
  const dim = d.st === "agotado" || d.st === "suspendido" || d.st === "vencido";
  const c = V(p, { role: "card", name: "Tarjeta abono " + d.from + " a " + d.to + " " + d.st, padding: 16, gap: 12, cornerRadius: 16, fill: F("surface-0"), stroke: ST("border-200", 1), effects: SH.sm });
  const top = H(c, { justifyContent: "space_between", alignItems: "start", gap: 8 });
  const t = V(top, { width: "fill_container", gap: 2 });
  T(t, "Tramo " + d.n + " de 2", { s: 12, w: 600, c: "ink-500" });
  T(t, d.from, { s: 17, w: 700, fill: true, lh: 1.25 });
  const r = H(t, { gap: 6 });
  IC(r, "arrow-left-right", 16, "ink-700");
  T(r, d.to, { s: 17, w: 700, fill: true, lh: 1.25 });
  Badge(top, d.st);
  I(c, { type: "rectangle", name: "Separador", width: "fill_container", height: 1, fill: F("border-200") });
  const m = H(c, { gap: 16, alignItems: "end" });
  const a = V(m, { width: "fill_container", gap: 2 }); T(a, "Vigencia", { s: 12, w: 600, c: "ink-500" }); T(a, d.vig || "Noviembre 2026", { s: 15, w: 600, fill: true, lh: 1.3 });
  const b = V(m, { width: "fit_content", gap: 2, alignItems: "end" });
  T(b, "Saldo", { s: 12, w: 600, c: "ink-500" });
  T(b, d.saldo + " de " + d.ini, { s: 22, w: 800, lh: 1.1, c: d.st === "activo" ? "ink-900" : "ink-700" });
  SaldoBar(c, d.saldo, d.ini, ST_COLOR[d.st]);
  if (d.nota) {
    const n = H(c, { gap: 8, padding: [8, 12], cornerRadius: 8, fill: F(d.st === "suspendido" ? "warning-100" : "surface-50"), alignItems: "start" });
    IC(n, d.st === "suspendido" ? "circle-pause" : "info", 16, d.st === "suspendido" ? "warning-800" : "ink-700");
    T(n, d.nota, { s: 14, w: 500, c: d.st === "suspendido" ? "warning-800" : "ink-700", fill: true, lh: 1.3 });
  }
  const act = H(c, { height: 48, justifyContent: "space_between", name: "Accion mostrar QR" });
  T(act, d.cta || "Mostrar QR de este tramo", { s: 15, w: 700, c: "primary-700", lh: 1.2 });
  IC(act, "chevron-right", 22, "primary-700");
  return c;
}
const A1 = { n: 1, from: P1.a, to: P1.b, st: "activo", saldo: 18, ini: 20 };
const A2 = { n: 2, from: P2.a, to: P2.b, st: "activo", saldo: 20, ini: 20 };
function abonosHeader(b) { title(b, "Mis abonos", "Un abono por tramo, con saldo y QR propios."); }

let [x, y] = pos(14);
let b = Screen("M28 Mis abonos", x, y, { tabs: TABS_P, active: 2 });
abonosHeader(b);
AbonoCard(b, A1);
AbonoCard(b, A2);

function skeletonCard(p) {
  const c = V(p, { role: "card", name: "Tarjeta cargando", padding: 16, gap: 12, cornerRadius: 16, fill: F("surface-0"), stroke: ST("border-200", 1) });
  const top = H(c, { justifyContent: "space_between", gap: 8 });
  const t = V(top, { width: "fill_container", gap: 8 });
  I(t, { type: "rectangle", name: "Barra", width: 180, height: 16, cornerRadius: 8, fill: F("surface-100") });
  I(t, { type: "rectangle", name: "Barra", width: 120, height: 16, cornerRadius: 8, fill: F("surface-100") });
  I(top, { type: "rectangle", name: "Barra insignia", width: 84, height: 28, cornerRadius: 14, fill: F("surface-100") });
  I(c, { type: "rectangle", name: "Separador", width: "fill_container", height: 1, fill: F("border-200") });
  I(c, { type: "rectangle", name: "Barra", width: 220, height: 14, cornerRadius: 7, fill: F("surface-100") });
  I(c, { type: "rectangle", name: "Barra de saldo", width: "fill_container", height: 8, cornerRadius: 4, fill: F("surface-100") });
}
[x, y] = pos(15);
b = Screen("M29 Mis abonos - cargando", x, y, { tabs: TABS_P, active: 2 });
abonosHeader(b);
const ld = H(b, { gap: 8, name: "Estado de carga" });
IC(ld, "loader", 18, "ink-700"); T(ld, "Cargando tus abonos…", { s: 14, w: 500, c: "ink-700", fill: true });
skeletonCard(b); skeletonCard(b);

[x, y] = pos(16);
b = Screen("M30 Mis abonos - sin abonos", x, y, { tabs: TABS_P, active: 2 });
title(b, "Mis abonos", "Un abono por cada tramo.");
const em = V(b, { name: "Estado vacío", alignItems: "center", padding: [32, 16], gap: 12 });
const ei = H(em, { width: 72, height: 72, cornerRadius: 36, justifyContent: "center", fill: F("surface-100") });
IC(ei, "id-card", 32, "ink-700");
T(em, "Todavía no tenés abonos asignados", { s: 18, w: 700, a: "center", fill: true, lh: 1.3 });
T(em, "Cuando te asignen un abono, vas a ver acá uno por cada tramo de tu itinerario.", { s: 15, c: "ink-500", a: "center", fill: true });
Banner(b, "info", "¿Querés un abono?", "Pedilo en la administración de Berrutti. Mientras tanto, podés comprar tickets sueltos en Buscar.");

[x, y] = pos(17);
b = Screen("M31 Mis abonos - error", x, y, { tabs: TABS_P, active: 2 });
abonosHeader(b);
Banner(b, "error", "No pudimos cargar tus abonos", "Revisá tu conexión e intentá de nuevo. Tus abonos y sus saldos no cambiaron.", { action: "Reintentar" });

// ---- Detalle del abono con QR ----
function abonoDetail(name, x, y, d, o = {}) {
  const b = Screen(name, x, y, { back: true, title: "Abono", pad: [12, 16], gap: 12 });
  const top = H(b, { justifyContent: "space_between", alignItems: "start", gap: 8 });
  const t = V(top, { width: "fill_container", gap: 0 });
  T(t, "Abono · tramo " + d.n + " de 2", { s: 12, w: 600, c: "ink-500" });
  T(t, d.from, { s: 18, w: 700, fill: true, lh: 1.25 });
  const r = H(t, { gap: 6 });
  IC(r, "arrow-left-right", 18, "ink-900");
  T(r, d.to, { s: 18, w: 700, fill: true, lh: 1.25 });
  Badge(top, d.st);
  const card = V(b, { role: "card", name: "Panel QR abono " + d.st, alignItems: "center", padding: 16, gap: 12, cornerRadius: 16, fill: F("surface-0"), stroke: ST("border-200", 1), effects: SH.sm });
  const q = V(card, { name: o.dim ? "QR atenuado" : "QR", width: "fit_content", alignItems: "center", opacity: o.dim ? 0.2 : 1 });
  QR(q, 188);
  if (o.msg) {
    const m = H(card, { gap: 8, padding: 12, cornerRadius: 12, fill: F(o.msg.bg), alignItems: "start" });
    IC(m, o.msg.icon, 20, o.msg.fg);
    T(V(m, { width: "fill_container" }), o.msg.t, { s: 14, w: 500, c: o.msg.fg, fill: true, lh: 1.3 });
  } else {
    const m = H(card, { gap: 8, padding: [8, 12], cornerRadius: 12, fill: F("info-100"), alignItems: "start" });
    IC(m, "arrow-left-right", 18, "info-700");
    T(V(m, { width: "fill_container" }), "Vale en los dos sentidos: ida y vuelta entre " + d.from + " y " + d.to + ".", { s: 14, w: 500, c: "info-700", fill: true, lh: 1.3 });
  }
  const g = H(card, { gap: 12, alignItems: "start" });
  kv(g, "Vigencia", "Noviembre 2026");
  const s = V(g, { width: "fill_container", gap: 2 }); T(s, "Saldo", { s: 12, w: 600, c: "ink-500" }); T(s, d.saldo + " de " + d.ini + " viajes", { s: 15, w: 700, fill: true, lh: 1.3 });
  T(b, "El saldo se actualiza cuando el cobrador valida el abono.", { s: 13, c: "ink-500", fill: true, lh: 1.3 });
  Btn(b, "Ver el otro tramo", { v: "secondary", icon: "arrow-left-right", h: 52 });
  return b;
}
[x, y] = pos(18);
abonoDetail("M32 Abono - detalle QR del tramo", x, y, A1);

[x, y] = pos(19);
b = Screen("M33 Mis abonos - agotado y suspendido", x, y, { tabs: TABS_P, active: 2 });
abonosHeader(b);
AbonoCard(b, { n: 1, from: P1.a, to: P1.b, st: "agotado", saldo: 0, ini: 20, cta: "Ver detalle" });
AbonoCard(b, { n: 2, from: P2.a, to: P2.b, st: "suspendido", saldo: 12, ini: 20, cta: "Ver detalle" });

[x, y] = pos(20);
abonoDetail("M34 Abono - detalle agotado", x, y, { n: 1, from: P1.a, to: P1.b, st: "agotado", saldo: 0, ini: 20 },
  { dim: true, msg: { bg: "surface-100", fg: "ink-700", icon: "circle-slash", t: "Sin saldo: usaste los 20 viajes de este abono. No sirve para viajar." } });

[x, y] = pos(21);
abonoDetail("M35 Abono - detalle suspendido", x, y, { n: 2, from: P2.a, to: P2.b, st: "suspendido", saldo: 12, ini: 20 },
  { dim: true, msg: { bg: "warning-100", fg: "warning-800", icon: "circle-pause", t: "Suspendido por la administración. No sirve hasta que se reactive; tu saldo de 12 viajes se conserva." } });

// ---- Cobrador: resultado de un abono escaneado en «Validar» ----
const TRAMO = "Ombúes de Lavalle a Radial", SERV = "07:00 · Ombúes de Lavalle – Colonia";
function abonoResult(name, x, y, o) {
  const b = Screen(name, x, y, { tabs: TABS_C, active: 0, gap: 16 });
  const p = V(b, { name: "Resultado " + o.t, alignItems: "center", padding: [24, 20], gap: 12, cornerRadius: 16, fill: F(o.bg), stroke: ST(o.fg, 2) });
  IC(p, o.icon, 64, o.fg);
  T(p, o.t, { s: 28, w: 800, c: o.fg, a: "center", fill: true, lh: 1.15 });
  T(p, o.d, { s: 16, w: 500, c: o.fg, a: "center", fill: true, lh: 1.4 });
  if (o.big) {
    const sb = V(p, { name: "Saldo restante", alignItems: "center", padding: [8, 0, 0, 0], gap: 0 });
    T(sb, o.big[0], { s: 40, w: 800, c: o.fg, a: "center", fill: true, lh: 1.1 });
    T(sb, o.big[1], { s: 14, w: 600, c: o.fg, a: "center", fill: true, lh: 1.3 });
  }
  const info = V(b, { padding: 16, gap: 12, cornerRadius: 12, fill: F("surface-0"), stroke: ST("border-200", 1) });
  kv(info, "Tramo actual", TRAMO);
  o.kv.forEach(([k, v]) => kv(info, k, v));
  o.btns.forEach(([l, v, ic]) => Btn(b, l, { v, icon: ic, h: 56 }));
  return b;
}
const ESC = ["Escanear otro", "accent", "scan-line"];
[x, y] = pos(22);
abonoResult("M36 Cobrador - abono válido", x, y, { bg: "success-100", fg: "success-700", icon: "circle-check", t: "Abono válido",
  d: "Confirmado por el servidor. Se descontó 1 viaje. Puede viajar.", big: ["17 de 20", "viajes restantes"],
  kv: [["Abono", "Ombúes de Lavalle – Radial (ida y vuelta)"], ["Vigencia", "Noviembre 2026"]] , btns: [ESC] });
[x, y] = pos(23);
abonoResult("M37 Cobrador - abono sin saldo", x, y, { bg: "error-100", fg: "error-700", icon: "circle-slash", t: "Sin saldo",
  d: "Este abono está agotado. No es válido para viajar.", big: ["0 de 20", "viajes restantes"],
  kv: [["Abono", "Ombúes de Lavalle – Radial"], ["Vigencia", "Noviembre 2026"]], btns: [ESC] });
[x, y] = pos(24);
abonoResult("M38 Cobrador - abono vencido", x, y, { bg: "error-100", fg: "error-700", icon: "calendar-x", t: "Abono vencido",
  d: "La vigencia del abono terminó. No es válido para viajar.",
  kv: [["Abono", "Ombúes de Lavalle – Radial"], ["Vigencia", "Octubre 2026 (terminó el 31/10)"], ["Saldo", "No se modificó"]], btns: [ESC] });
[x, y] = pos(25);
abonoResult("M39 Cobrador - abono suspendido", x, y, { bg: "warning-100", fg: "warning-800", icon: "circle-pause", t: "Abono suspendido",
  d: "La administración lo suspendió. No es válido hasta que se reactive. Indicá al pasajero que consulte en la administración.",
  kv: [["Abono", "Ombúes de Lavalle – Radial"], ["Vigencia", "Noviembre 2026"], ["Saldo", "No se modificó"]], btns: [ESC] });
[x, y] = pos(26);
abonoResult("M40 Cobrador - abono de otro tramo", x, y, { bg: "error-100", fg: "error-700", icon: "route-off", t: "Tramo incorrecto",
  d: "Este abono es de otro tramo. No es válido en este tramo.",
  kv: [["Tramo del abono", "Radial a Colonia"], ["Abono", "No se consumió · sigue vigente"], ["Qué hacer", "Pedí al pasajero que muestre el abono de este tramo"]], btns: [ESC] });
