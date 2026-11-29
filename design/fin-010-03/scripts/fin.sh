#!/bin/bash
# uso: scripts/fin.sh <pagina> [prefijo] — refine de cada raíz (solo las cuyo nombre empieza por prefijo, si se indica)
# y restablece height fit_content (refine lo fija en un valor fijo). OP_PORT=<n> apunta al servidor en ese puerto.
export PATH=$PATH:/c/Users/User/.openpencil/bin
PORT=${OP_PORT:+--port $OP_PORT}
for id in $(op get --page "$1" --depth 0 $PORT | python -I -c "import sys,json; p=sys.argv[1]; print(' '.join(n['id'] for n in json.load(sys.stdin)['nodes'] if n['name'].startswith(p)))" "${2:-}"); do
  echo "refine $id: $(op design:refine --root-id $id --page $1 $PORT | python -I -c "import sys,json; d=json.load(sys.stdin); print(d.get('totalNodeCount'), [f['fix'] for f in d.get('fixes',[])])")"
  op update $id '{"height":"fit_content"}' --page $1 $PORT >/dev/null
done
