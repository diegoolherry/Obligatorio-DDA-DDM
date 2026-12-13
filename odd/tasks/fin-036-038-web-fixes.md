# FIN-036, FIN-037, FIN-038: fixes from the deployed Web E2E

These are three independent fixes found by the FIN-027 E2E. Each one gets its own branch and PR.
Backlog authority: `docs/tasks.json` FIN-036, FIN-037 and FIN-038 (Diego; reviewer Enzo). The acceptance criteria there are authoritative.

## Specs

- S1 (FIN-036): "La búsqueda de hoy ofrece salidas que ya pasaron" → Diego chose "Solo las que aún no salieron". For today in Uruguay time, the API excludes itineraries whose first departure already left. Quote and purchase reject a departed service. The Web uses today in Uruguay time as the default date.
- S2 (FIN-037): "La hora de llegada difiere entre Horarios y la búsqueda (09:50 contra 09:55)" → Diego chose "≈09:55 (aproximada)". A departure absorbed by another (`SalidasCompartidas`) shows the carrier's published times from the shared stop onward, marked approximate. Estimated fares must not change unless approved.
- S3 (FIN-038): "Mercado Pago muestra «Producto sin nombre» en el checkout" → Diego chose "Origen → destino y fecha". The order includes `items: [{ title: "Pasaje Berrutti: <origen> → <destino>, dd-mm-aaaa", unit_price: <total>, quantity: 1 }]`. Per the Mercado Pago docs (Checkout Pro Orders, "Create order for multiple items"), `total_amount` must equal the sum of `unit_price × quantity`. The title has no personal data.

## Tasks

- T1 (S1): FIN-036 on branch `fix/fin-036-salidas-pasadas`. Commit: 320cfe2 (PR #229, merge 970f036).
- T2 (S2): FIN-037 on branch `fix/fin-037-llegada-compartida`. Commit: 8ab42d9 (PR #227, merge 6d5a921).
- T3 (S3): FIN-038 on branch `fix/fin-038-titulo-checkout`. Commit: dd689e8 (PR #228, merge 30a869c); date format fix on `fix/fin-038-fecha-titulo` (L5).

## Log

- L1 (Diego, 2026-12-12): "estos somos nosotros creando usuraios: Correos con pinta de reales en la base demo: FajardoEnzo38@gmail.com, diegopasajero@gmail.com, eric123@gmail.com / esto habria q arreglarlo. La hora de llegada difiere entre Horarios y la búsqueda (09:50 contra 09:55) / Un itinerario con transbordo va hasta Colonia y vuelve a pasar por Carmelo / La búsqueda de hoy ofrece salidas que ya pasaron / Mercado Pago muestra «Producto sin nombre» en el checkout".
- L2: Decisions: arrival "≈09:55 (aproximada)", past departures "Solo las que aún no salieron", MP title "Origen → destino y fecha". The backtracking transfer bug is deferred: "no entiendo el bug, lo hablamos dsp". The real-looking emails are the team's own accounts and stay as they are.
- L3: Root causes (explorer): S1 `ItinerariosService.cs:70` filters the whole day and has no clock. The Web defaults to `Reloj.GetLocalNow()`, which uses the server zone. S2 `EstimadorHoras` estimates the CAR-NP arrival (+30 min), while the generated service uses the published COL-NP arrival. S3 `MercadoPagoCheckoutClient.cs:39-44` / `CrearOrdenRequest` (~423) sends no items.
- L4 (2026-12-13, production walkthrough on 970f036): FIN-036 and FIN-037 pass. Today's search at 15:07 -03:00 offers only later departures; Horarios and search show Carmelo 09:20 → Nueva Palmira ≈09:55 (Sat 19/12) and 14:15 → ≈14:50 (Sun 20/12). FIN-038 fails: the Mercado Pago TEST checkout shows "Pasaje Berrutti: Ombúes → Colonia, 14122026" (IC-21, unpaid) because Mercado Pago strips "/" from item titles.
- L5 (Diego, 2026-12-13): date format "14-12-2026" (dd-mm-aaaa) instead of dd/mm/aaaa. S3 and the FIN-038 acceptance criterion are updated accordingly.
- L6 (2026-12-13, production on 4981c7d): the Mercado Pago TEST checkout shows "Pasaje Berrutti: Ombúes → Colonia, 14-12-2026" and $ 350, equal to the quote (IC-22, unpaid). FIN-036, FIN-037 and FIN-038 closed; Enzo's approval reported by Diego, not recorded on GitHub.
