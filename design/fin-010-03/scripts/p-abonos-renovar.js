// W13 · Renovar abonos: confirmación (el conjunto nuevo reemplaza al actual)
const { root, main } = DeskPage("W13-abonos-renovar", 15400, "abonos", "admin");
Title(main, "Renovar abonos", "Revisá el conjunto actual y el nuevo antes de confirmar.");
const who = H(main, { name: "Pasajero", gap: 12 });
IC(who, "user", 22, "ink-700");
T(who, "Lucía Pereyra", { s: 18, w: 700, lh: 1.25 }); T(who, "lucia.pereyra@ejemplo.com", { s: 15, c: "ink-500", lh: 1.3, fill: true });
StateBox(main, "warn", "El conjunto nuevo reemplaza al actual", "Los abonos de Noviembre 2026 dejan de usarse y el saldo sobrante se pierde: no se traslada al conjunto nuevo. Esta acción no se puede deshacer.");
const row = H(main, { gap: 24, alignItems: "start" });
function Col(titulo, tag, kind, mes, vig, filas, o) {
  const c = Card(row, { name: titulo, gap: 12, stroke: ST(kind === "n" ? "border-200" : "primary-600", kind === "n" ? 1 : 2) });
  const h = H(c, { gap: 8 }); T(h, titulo, { s: 20, w: 700, lh: 1.25, fill: true, name: "H3" }); Tag(h, tag, kind);
  T(c, mes + " · " + vig, { s: 15, c: "ink-700", fill: true, lh: 1.3 });
  filas.forEach((f, i) => {
    Sep(c);
    const r = V(c, { name: "Abono " + f[0] + " a " + f[1], gap: 8 });
    Tramo(r, f[0], f[1], { s: 17 });
    if (o.nuevo) { const u = H(r, { gap: 8 }); T(u, "Unidades iniciales", { s: 14, c: "ink-500", lh: 1.3 }); T(u, "20", { s: 16, w: 700, lh: 1.3 }); }
    else { Saldo(r, f[2], 20, { big: 18, barW: 440 }); const pr = H(r, { gap: 8 }); AbBadge(pr, "Activo"); const lo = H(pr, { gap: 6 }); IC(lo, "circle-minus", 16, "error-700"); T(lo, "Se pierden " + f[2] + " unidades", { s: 14, w: 700, c: "error-700", lh: 1.3 }); }
  });
  return c;
}
Col("Conjunto actual", "Se reemplaza", "n", "Noviembre 2026", "01/11 al 30/11/2026", [[TR1[0], TR1[1], 14], [TR2[0], TR2[1], 20]], {});
const mid = V(row, { width: 32, height: 200, justifyContent: "center", alignItems: "center", name: "Flecha de reemplazo" });
IC(mid, "arrow-right", 28, "ink-700");
Col("Conjunto nuevo", "Sin crear", "w", "Diciembre 2026", "01/12 al 31/12/2026", [[TR1[0], TR1[1]], [TR2[0], TR2[1]]], { nuevo: true });
const fm = Card(main, { name: "Datos de la renovación", gap: 16 });
T(fm, "Datos de la renovación", { s: 18, w: 700, lh: 1.25, fill: true, name: "H3" });
const fr = H(fm, { gap: 16, alignItems: "start" });
FW(fr, "fill_container", "Mes", "Diciembre 2026", { trail: "calendar", help: "Vigencia: 01/12 al 31/12/2026" });
FW(fr, "fill_container", "Unidades por abono", "20", { help: "Misma cantidad inicial para los dos abonos" });
FW(fr, "fill_container", "Itinerario", "Ombúes a Colonia (2 tramos)", { st: "disabled", help: "Se conserva el itinerario del conjunto actual" });
const bb = H(main, { gap: 12 });
Btn(bb, "Confirmar renovación", { width: 260, icon: "refresh-cw" });
Btn(bb, "Cancelar", { v: "secondary", width: 160 });
T(bb, "El conjunto actual sigue vigente, con su saldo, hasta que el sistema confirme la renovación.", { s: 14, c: "ink-500", fill: true, lh: 1.4 });
Footer(root, false);
