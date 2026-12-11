#!/usr/bin/env bash
# Build the native decision-making library and run the G5 test suite (Ubuntu 24.04 / WSL).
#
#   scripts/test.sh            # unit tests only (no native lib, no data files) -- fast
#   scripts/test.sh native     # build native lib, run only native tests
#   scripts/test.sh all        # build native lib, run everything
#
# Prerequisites: sudo apt install -y dotnet-sdk-10.0 build-essential libtbb-dev
# Extra arguments after the mode are passed to `dotnet test` (e.g. --filter "FullyQualifiedName~Chipzen").
set -euo pipefail

ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
MODE="${1:-unit}"
shift || true

PROJECT="$ROOT/src/G5.Tests/G5.Tests.csproj"
RESULTS="$ROOT/TestResults"

case "$MODE" in
  unit)   FILTER="Category!=Native" ; NEED_NATIVE=0 ;;
  native) FILTER="Category=Native"  ; NEED_NATIVE=1 ;;
  all)    FILTER=""                 ; NEED_NATIVE=1 ;;
  *) echo "usage: $0 [unit|native|all] [dotnet test args...]" >&2; exit 2 ;;
esac

for tool in dotnet; do
  command -v "$tool" >/dev/null || { echo "ERROR: '$tool' not found. sudo apt install -y dotnet-sdk-10.0" >&2; exit 1; }
done

if [[ "$NEED_NATIVE" == 1 ]]; then
  command -v g++ >/dev/null || { echo "ERROR: g++ not found. sudo apt install -y build-essential libtbb-dev" >&2; exit 1; }
  echo "==> Building native library (src/DecisionMaking/libdec_making.so)"
  make -C "$ROOT/src/DecisionMaking" -j"$(nproc)"
fi

echo "==> dotnet test ($MODE)"
ARGS=(test "$PROJECT" --logger "console;verbosity=normal" --logger "trx;LogFileName=g5-tests.trx" --results-directory "$RESULTS")
if [[ -n "$FILTER" ]]; then
  ARGS+=(--filter "$FILTER")
fi

set +e
dotnet "${ARGS[@]}" "$@"
STATUS=$?
set -e

echo
if [[ $STATUS -eq 0 ]]; then
  echo "==> ALL TESTS PASSED ($MODE). Results: $RESULTS/g5-tests.trx"
else
  echo "==> TESTS FAILED ($MODE), exit code $STATUS. Results: $RESULTS/g5-tests.trx"
fi
exit $STATUS
