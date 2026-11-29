#!/bin/bash
# uso: [OP_PORT=4517] scripts/run.sh <pagina> <script.js>   (concatena prelude.js + script; OP_PORT opcional)
export PATH=$PATH:/c/Users/User/.openpencil/bin
op() { command op ${OP_PORT:+--port "$OP_PORT"} "$@"; }
d=$(dirname "$0"); out=$(mktemp --suffix=.js)
cat "$d/tokens.js" "$d/prelude.js" "$d/$2" > "$out"
op design @"$out" --page "$1" | head -c 400
rm -f "$out"
