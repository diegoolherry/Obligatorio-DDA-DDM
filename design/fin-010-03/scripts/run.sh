#!/bin/bash
# uso: scripts/run.sh <pagina> <script.js> [extra.js ...]   (concatena prelude.js + web.js + script)
# OP_PORT=<n> apunta al servidor en ese puerto (por defecto el del CLI). Los extra.js se insertan antes del script.
export PATH=$PATH:/c/Users/User/.openpencil/bin
PORT=${OP_PORT:+--port $OP_PORT}
d=$(dirname "$0"); out=$(mktemp --suffix=.js)
page=$1; script=$2; shift 2
cat "$d/prelude.js" "$d/web.js" "$d/home-common.js" "$d/n-common.js" > "$out"
for e in "$@"; do cat "$d/$e" >> "$out"; done
cat "$d/$script" >> "$out"
op design @"$out" --page "$page" $PORT | python -I -c "import sys,json; d=json.load(sys.stdin); print(\"nodos\", d.get(\"nodeCount\"), d.get(\"error\", \"\"))"
rm -f "$out"
