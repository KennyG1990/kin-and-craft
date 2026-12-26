#!/bin/bash
# Checks the recipes with this text in their name, and draws them: show.sh "text" [options of the check].
here=$(cd "$(dirname "$0")" && pwd); out=${PICS:-$here/../run}; mkdir -p "$out"; what=$1; shift
rm -f "$out/drawn.json"
SKIP="turned [123]" bash "$here/run.sh" --random 0 --turns ${TURNS:-1} --only "$what" --land nowhere --pictures "$(cygpath -m "$out" 2>/dev/null || echo "$out")/drawn.json" "$@"
[ -f "$out/drawn.json" ] && python "$here/../draw.py" "$out/drawn.json" "$out" "${DRAW:-$what}"
