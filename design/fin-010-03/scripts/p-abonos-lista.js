// W10 · Administración de abonos: lista por pasajero; Renovar, Suspender y Reactivar actúan sobre el conjunto entero
const { root, main } = DeskPage("W10-abonos-lista", 11200, "abonos", "admin");
Title(main, "Abonos", "Conjuntos de abonos por pasajero: un abono por tramo del itinerario, cada uno con su saldo. Suspender y reactivar afectan al conjunto entero.");
const tb = H(main, { name: "Barra de herramientas", gap: 16, alignItems: "end" });
FW(tb, "fill_container", "Pasajero", "", { icon: "search", placeholder: "Buscar por nombre o correo" });
FW(tb, 260, "Estado", "Todos los estados", { trail: "chevron-down" });
Btn(tb, "Asignar abonos", { width: 220, icon: "plus" });
const cols = H(main, { name: "Encabezado de columnas", height: 44, padding: [0, 24], gap: 16, cornerRadius: 8, fill: F("surface-100") });
T(cols, "Tramo", { s: 14, w: 700, lh: 1.2, fill: true }); T(cols, "Vigencia", { s: 14, w: 700, lh: 1.2, width: 180 });
T(cols, "Saldo", { s: 14, w: 700, lh: 1.2, width: 200 }); T(cols, "Estado", { s: 14, w: 700, lh: 1.2, width: 130 });
// accion: "suspender" | "reactivar" | null (el estado del conjunto lo decide la API)
function Conj(nombre, mail, mes, itin, vig, filas, accion) {
  const c = Card(main, { name: "Conjunto " + nombre + " " + itin, padding: [8, 24, 8, 24], gap: 0 });
  const h = H(c, { name: "Conjunto " + nombre + " " + mes, height: 80, gap: 16 });
  const t = V(h, { gap: 2 });
  T(t, nombre, { s: 18, w: 700, lh: 1.25, fill: true }); T(t, mail, { s: 14, c: "ink-500", fill: true, lh: 1.3 });
  const m = V(h, { width: "fit_content", gap: 4, alignItems: "end" });
  const m1 = H(m, { width: "fit_content", gap: 8 }); T(m1, "Conjunto de", { s: 14, c: "ink-700", lh: 1.2 }); Tag(m1, mes, "a");
  T(m, itin, { s: 13, c: "ink-500", lh: 1.2 });
  TextBtn(h, "Renovar conjunto", "refresh-cw", "primary-700", { name: "Renovar " + nombre + " " + itin, height: 44, padding: [0, 14], stroke: ST("primary-600", 2), fill: F("surface-0") });
  if (accion === "suspender") TextBtn(h, "Suspender conjunto", "pause", "error-700", { name: "Suspender conjunto " + nombre + " " + itin, height: 44, padding: [0, 14], stroke: ST("error-700", 2), fill: F("surface-0") });
  if (accion === "reactivar") TextBtn(h, "Reactivar conjunto", "play", "primary-700", { name: "Reactivar conjunto " + nombre + " " + itin, height: 44, padding: [0, 14], stroke: ST("primary-600", 2), fill: F("surface-0") });
  Sep(c);
  filas.forEach((f, i) => {
    const r = H(c, { name: "Abono " + f[0] + " a " + f[1], height: 64, gap: 16 });
    Tramo(r, f[0], f[1], { width: "fill_container" });
    T(r, vig, { s: 15, lh: 1.3, width: 180 });
    const s = H(r, { width: 200 }); Saldo(s, f[2], f[3], { width: 180, big: 18, barW: 180 });
    const e = H(r, { width: 130 }); AbBadge(e, f[4]);
    if (i < filas.length - 1) Sep(c);
  });
  return c;
}
Conj("Lucía Pereyra", "lucia.pereyra@ejemplo.com", "Noviembre 2026", "Ombúes a Colonia (2 tramos)", "01/11 al 30/11/2026", [[TR1[0], TR1[1], 14, 20, "Activo"], [TR2[0], TR2[1], 20, 20, "Activo"]], "suspender");
Conj("Lucía Pereyra", "lucia.pereyra@ejemplo.com", "Noviembre 2026", "Carmelo a Colonia (directo)", "01/11 al 30/11/2026", [["Carmelo", "Colonia", 10, 10, "Activo"]], "suspender");
Conj("Valentina Núñez", "valentina.nunez@ejemplo.com", "Noviembre 2026", "Ombúes a Colonia (2 tramos)", "01/11 al 30/11/2026", [[TR1[0], TR1[1], 8, 20, "Suspendido"], [TR2[0], TR2[1], 20, 20, "Suspendido"]], "reactivar");
Conj("Mateo Silva", "mateo.silva@ejemplo.com", "Noviembre 2026", "Carmelo a Colonia (directo)", "01/11 al 30/11/2026", [["Carmelo", "Colonia", 0, 10, "Agotado"]], null);
Conj("Camila Rocha", "camila.rocha@ejemplo.com", "Octubre 2026", "Ombúes a Colonia (2 tramos)", "01/10 al 31/10/2026", [[TR1[0], TR1[1], 3, 20, "Vencido"], [TR2[0], TR2[1], 9, 20, "Vencido"]], null);
T(main, "Dos conjuntos en el mismo mes solo con itinerarios distintos. Renovar reemplaza al conjunto actual y el saldo sobrante se pierde. El sistema decide el estado.", { s: 14, c: "ink-500", fill: true, lh: 1.4, name: "Nota" });
Footer(root, false);
