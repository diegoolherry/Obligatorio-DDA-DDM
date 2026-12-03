// W15 · Mis abonos (pasajero, Blazor): una tarjeta por abono y estados especiales
const { root, main } = DeskPage("W15-mis-abonos", 18200, "misabonos", "pasajero");
Title(main, "Mis abonos", "Cada abono tiene su par de paradas, su vigencia, su saldo y su QR. Mostrá el del tramo en el que viajás.");
const ev = H(main, { gap: 8 }); IC(ev, "circle-check", 20, "success-700");
T(ev, "2 abonos del conjunto de Noviembre 2026. Saldos consultados el 13/11/2026 10:42.", { s: 16, w: 600, lh: 1.3, fill: true, name: "Estado de la consulta" });
function AbCard(p, o) {
  const c = Card(p, { name: "Tarjeta abono " + o.a + " a " + o.b + " " + o.st, gap: 16, width: "fill_container" });
  const t = H(c, { gap: 8, alignItems: "start" });
  T(t, "Abono " + o.n, { s: 13, w: 700, c: "ink-500", lh: 1.2, fill: true });
  AbBadge(t, o.st);
  const tr = V(c, { gap: 2 });
  T(tr, o.a, { s: 20, w: 700, lh: 1.25, fill: true });
  const r = H(tr, { gap: 6 }); IC(r, "arrow-down", 18, "ink-700"); T(r, o.b, { s: 20, w: 700, lh: 1.25, fill: true });
  T(c, "Sirve en ambos sentidos de este par de paradas.", { s: 14, c: "ink-500", fill: true, lh: 1.3 });
  Sep(c);
  const m = H(c, { gap: 16, alignItems: "start" });
  const v = V(m, { gap: 2, width: "fill_container" }); T(v, "Vigencia", { s: 12, w: 600, c: "ink-500" }); T(v, o.vig, { s: 15, w: 600 });
  const s = V(m, { gap: 2, width: "fill_container" }); T(s, "Saldo", { s: 12, w: 600, c: "ink-500" }); Saldo(s, o.rest, o.tot, { big: 24, barW: 220 });
  Sep(c);
  if (o.st === "Activo") {
    const a = H(c, { height: 48, justifyContent: "space_between", name: "Accion mostrar QR" });
    T(a, "Mostrar QR de este abono", { s: 15, w: 700, c: "primary-700", lh: 1.2 }); IC(a, "chevron-right", 22, "primary-700");
  } else {
    const a = H(c, { gap: 8, alignItems: "start", name: "Sin QR" });
    IC(a, "info", 18, "ink-700"); T(a, o.msg, { s: 14, c: "ink-700", fill: true, lh: 1.4 });
  }
  return c;
}
const g = H(main, { gap: 24, alignItems: "start", name: "Abonos vigentes" });
AbCard(g, { n: 1, a: TR1[0], b: TR1[1], vig: "01/11 al 30/11/2026", rest: 14, tot: 20, st: "Activo" });
AbCard(g, { n: 2, a: TR2[0], b: TR2[1], vig: "01/11 al 30/11/2026", rest: 20, tot: 20, st: "Activo" });
StateBox(main, "info", "Los saldos se actualizan solo con la validación", "Si el cobrador valida un abono, el saldo cambia cuando consultás de nuevo. Esta pantalla no lo descuenta por su cuenta.");
H2(main, "Otros estados");
const h = H(main, { gap: 24, alignItems: "start", name: "Estados especiales" });
AbCard(h, { n: 1, a: TR1[0], b: TR1[1], vig: "01/11 al 30/11/2026", rest: 8, tot: 20, st: "Suspendido", msg: "Este abono está suspendido y no se puede usar. Consultá con la administración." });
AbCard(h, { n: 1, a: "Carmelo", b: "Colonia", vig: "01/11 al 30/11/2026", rest: 0, tot: 10, st: "Agotado", msg: "Este abono no tiene unidades disponibles." });
AbCard(h, { n: 1, a: TR1[0], b: TR1[1], vig: "01/10 al 31/10/2026", rest: 3, tot: 20, st: "Vencido", msg: "Este abono venció el 31/10/2026." });
const e = H(main, { gap: 24, alignItems: "start", name: "Vacío y error" });
const e1 = V(e, { gap: 8 }); T(e1, "Sin abonos asignados", { s: 14, w: 700, c: "ink-500", fill: true, lh: 1.2 });
StateBox(e1, "empty", "Todavía no tenés abonos", "Cuando la administración te asigne un conjunto, lo vas a ver acá.");
const e2 = V(e, { gap: 8 }); T(e2, "Error al consultar", { s: 14, w: 700, c: "ink-500", fill: true, lh: 1.2 });
StateBox(e2, "error", "No se pudieron cargar tus abonos.", "Revisá tu conexión e intentá de nuevo.", "Reintentar");
const e3 = V(e, { gap: 8 }); T(e3, "Cargando", { s: 14, w: 700, c: "ink-500", fill: true, lh: 1.2 });
StateBox(e3, "load", "Cargando tus abonos…");
Footer(root, false);
