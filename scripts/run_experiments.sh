#!/usr/bin/env bash
# Runs every experiment configuration (not the sanity check) into results/<name>/.
# Usage: scripts/run_experiments.sh
set -euo pipefail
cd "$(dirname "$0")/.."
dotnet build -c Release src/Simulation > /dev/null
for config in baseline makers_1 makers_2 makers_5 makers_10 tick_0.1 fees_off longshot_10 longshot_25 longshot_50; do
  dotnet run -c Release --no-build --project src/Simulation -- run "experiments/$config.json" --out "results/$config"
done
