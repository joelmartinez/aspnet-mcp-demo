#!/usr/bin/env bash
# End-to-end verification: builds the solution, starts the server, and proves
#   1. /health answers anonymously,
#   2. /mcp rejects a request with no API key (401),
#   3. /api/catalog rejects a request with no API key (401),
#   4. a real MCP client connects with the key, lists the tools, and calls them,
#   5. /api/catalog answers with the key.
# Usage: scripts/verify-mcp.sh [port]
set -euo pipefail

PORT="${1:-5080}"
BASE="http://localhost:${PORT}"
KEY="demo-key-change-me"
ROOT="$(cd "$(dirname "$0")/.." && pwd)"
SERVER_LOG="$(mktemp)"
CLIENT_LOG="$(mktemp)"

cd "$ROOT"
dotnet build -c Release --nologo -v q

ASPNETCORE_URLS="$BASE" dotnet run --project src/McpDemo.Server -c Release --no-build --no-launch-profile \
    >"$SERVER_LOG" 2>&1 &
SERVER_PID=$!
trap 'kill "$SERVER_PID" 2>/dev/null || true' EXIT

echo "Waiting for $BASE/health ..."
for _ in $(seq 1 30); do
    if curl -sf "$BASE/health" >/dev/null 2>&1; then break; fi
    sleep 1
done
curl -sf "$BASE/health" >/dev/null
echo "OK: /health answered anonymously."

code=$(curl -s -o /dev/null -w '%{http_code}' -X POST "$BASE/mcp" \
    -H 'Content-Type: application/json' \
    -d '{"jsonrpc":"2.0","id":1,"method":"initialize","params":{}}')
[ "$code" = "401" ] || { echo "FAIL: /mcp without a key returned $code, expected 401"; exit 1; }
echo "OK: /mcp without a key returned 401."

code=$(curl -s -o /dev/null -w '%{http_code}' "$BASE/api/catalog")
[ "$code" = "401" ] || { echo "FAIL: /api/catalog without a key returned $code, expected 401"; exit 1; }
echo "OK: /api/catalog without a key returned 401."

MCP_ENDPOINT="$BASE/mcp" MCP_API_KEY="$KEY" \
    dotnet run --project src/McpDemo.Client -c Release --no-build | tee "$CLIENT_LOG"

grep -q "Echo: hello from the demo client" "$CLIENT_LOG"
grep -q "add -> 42" "$CLIENT_LOG"
grep -q "Cobalt Water Bottle" "$CLIENT_LOG"
grep -q "list_notes" "$CLIENT_LOG"
echo "OK: MCP client listed tools and called echo, add, search_catalog, add_note, list_notes."

curl -sf "$BASE/api/catalog?q=kitchen" -H "Authorization: Bearer $KEY" | grep -q "Cobalt Water Bottle"
echo "OK: /api/catalog answered with the key."

echo "All verification checks passed."
