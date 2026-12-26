#!/bin/bash
# Writes the modules and recipes, builds the check and runs it: run.sh [options of the check]. Two processes at most.
# FRESH=1 leaves the build out. DETAILS says how many details to print.
export PYTHONIOENCODING=utf-8
here=$(cd "$(dirname "$0")" && pwd); out=${PICS:-$here/../run}; mkdir -p "$out"
python "$here/modules.py" && python "$here/recipes.py" || exit 1
cd "$here/.."
if [ -z "$FRESH" ]; then
  dotnet build -c Release -v q -maxcpucount:2 2>&1 | grep error | cut -d'[' -f1 | sort -u | head -20 > "$out/errors.txt"
  if [ -s "$out/errors.txt" ]; then cat "$out/errors.txt"; exit 1; fi
fi
timeout 115 ./bin/Release/net10.0/modules.exe "$@" > "$out/out.txt"
grep -v "^     " "$out/out.txt" | cut -c1-300
grep "^     " "$out/out.txt" | grep -v "${SKIP:-nothing to skip}" | cut -c1-400 | head -${DETAILS:-25}
grep -q "^PASS [0-9]* s" "$out/out.txt"
