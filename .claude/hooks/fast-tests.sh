#!/usr/bin/env bash
# Ad Astra — Stop hook (P02-10, TST-9): before Claude finishes a reply, run the fast unit tests.
# Exit 0 = let Claude stop. Exit 2 = block the stop and show the failures to Claude, which then has to fix them.
#
# Fast = tests marked [Trait("Category","Fast")]. xunit v3 on Microsoft.Testing.Platform uses --filter-trait.
# --ignore-exit-code 8: a test project with no Fast tests (e.g. the integration project) is not a failure.

# If Claude is already continuing because of this hook, do not block again (avoids an endless loop).
if grep -q '"stop_hook_active"[[:space:]]*:[[:space:]]*true' /dev/stdin 2>/dev/null; then exit 0; fi

cd "${CLAUDE_PROJECT_DIR:-.}" || exit 0
[ -f AdAstra.slnx ] || exit 0                       # nothing to test yet

out=$(dotnet test --solution AdAstra.slnx --filter-trait "Category=Fast" --ignore-exit-code 8 2>&1)
code=$?
if [ $code -ne 0 ]; then
  {
    echo "Fast unit tests failed (exit $code). Fix them before finishing:"
    echo "$out" | grep -E "error|failed|Failed|total:|succeeded:" | head -30
  } >&2
  exit 2
fi
exit 0
