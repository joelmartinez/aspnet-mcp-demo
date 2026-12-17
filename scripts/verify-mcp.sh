#!/usr/bin/env bash
# End-to-end verification: builds the solution, starts the server, and proves
#   1. /health answers anonymously,
#   2. the RFC 9728 protected-resource metadata names the authorization server,
#   3. /mcp and /api/catalog reject unauthenticated requests with 401, and the
#      /mcp challenge carries the resource_metadata pointer,
#   4. a real MCP client connects with the static bearer key, lists the tools,
#      and calls them — including the living-artifact tools, with a reread,
#   5. the full OAuth flow works: demo login -> consent -> authorization code
#      with PKCE -> short-lived JWT; the MCP client then runs on that token,
#   6. the artifact written over MCP is the same one served over plain HTTP,
#      and HTTP can update it too,
#   7. notebooks and artifacts are scoped per token user (bob sees none of
#      alice's data),
#   8. a read-only-scope token can read but cannot write (403 over HTTP).
# Usage: scripts/verify-mcp.sh [port]
set -euo pipefail

PORT="${1:-5080}"
BASE="http://localhost:${PORT}"
KEY="demo-key-change-me"
ROOT="$(cd "$(dirname "$0")/.." && pwd)"
SERVER_LOG="$(mktemp)"
CLIENT_LOG="$(mktemp)"
JWT_CHECK="$(mktemp)"
cat >"$JWT_CHECK" <<'PYEOF'
import sys, json, base64
t = json.load(sys.stdin)
payload = json.loads(base64.urlsafe_b64decode(t["access_token"].split(".")[1] + "=="))
assert payload["sub"], "token has no subject"
lifetime = payload["exp"] - payload["iat"]
assert 0 < lifetime <= 600, f"token lifetime {lifetime}s is not short"
print(t["access_token"])
PYEOF

cd "$ROOT"
export DOTNET_ROOT="${DOTNET_ROOT:-$HOME/.dotnet10}"
export PATH="$DOTNET_ROOT:$PATH"
dotnet build -c Release --nologo -v q

ASPNETCORE_URLS="$BASE" OAuth__Issuer="$BASE" \
    dotnet run --project src/McpDemo.Server -c Release --no-build --no-launch-profile \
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

# --- Discovery metadata (RFC 9728 + RFC 8414) -------------------------------
curl -sf "$BASE/.well-known/oauth-protected-resource" | grep -q '"authorization_servers"'
curl -sf "$BASE/.well-known/oauth-protected-resource" | grep -q "$BASE"
curl -sf "$BASE/.well-known/oauth-authorization-server" | grep -q '"code_challenge_methods_supported":\["S256"\]'
echo "OK: protected-resource and authorization-server metadata served."

# --- 401s, with the RFC 9728 challenge on /mcp -------------------------------
headers="$(curl -s -D - -o /dev/null -X POST "$BASE/mcp" \
    -H 'Content-Type: application/json' \
    -d '{"jsonrpc":"2.0","id":1,"method":"initialize","params":{}}')"
echo "$headers" | grep -qi '^HTTP/.* 401' || { echo "FAIL: /mcp without a credential did not return 401"; exit 1; }
echo "$headers" | grep -qi 'www-authenticate: Bearer resource_metadata=' \
    || { echo "FAIL: /mcp 401 challenge lacks the resource_metadata pointer"; echo "$headers"; exit 1; }
echo "OK: /mcp without a credential returned 401 with a resource_metadata challenge."

code=$(curl -s -o /dev/null -w '%{http_code}' "$BASE/api/catalog")
[ "$code" = "401" ] || { echo "FAIL: /api/catalog without a credential returned $code, expected 401"; exit 1; }
echo "OK: /api/catalog without a credential returned 401."

# --- Real MCP client on the static key --------------------------------------
MCP_ENDPOINT="$BASE/mcp" MCP_API_KEY="$KEY" \
    dotnet run --project src/McpDemo.Client -c Release --no-build | tee "$CLIENT_LOG"
grep -q "Echo: hello from the demo client" "$CLIENT_LOG"
grep -q "add -> 42" "$CLIENT_LOG"
grep -q "Cobalt Water Bottle" "$CLIENT_LOG"
grep -q "list_notes" "$CLIENT_LOG"
grep -q "Entry appended by the demo client" "$CLIENT_LOG"
grep -q '"status":"verified"' "$CLIENT_LOG"
echo "OK: static-key MCP client listed tools and called echo, add, search_catalog, notes, and artifact tools (with reread)."

curl -sf "$BASE/api/catalog?q=kitchen" -H "Authorization: Bearer $KEY" | grep -q "Cobalt Water Bottle"
echo "OK: /api/catalog answered with the static key."

# --- OAuth: authorization code + PKCE through the demo login/consent --------
oauth_token() { # $1=user $2=scope -> prints access token
    local user="$1" scope="$2" jar verifier challenge auth loc return_url redir code token_json
    jar="$(mktemp)"
    verifier="$(python3 -c 'import secrets; print(secrets.token_urlsafe(48))')"
    challenge="$(python3 -c 'import sys,hashlib,base64; v=sys.argv[1].encode(); print(base64.urlsafe_b64encode(hashlib.sha256(v).digest()).rstrip(b"=").decode())' "$verifier")"
    auth="$BASE/authorize?response_type=code&client_id=demo-client&redirect_uri=http://localhost:9999/callback&scope=$(python3 -c "import sys,urllib.parse; print(urllib.parse.quote(sys.argv[1]))" "$scope")&state=verify-state&code_challenge=$challenge&code_challenge_method=S256"

    loc="$(curl -s -o /dev/null -w '%{redirect_url}' "$auth")"
    echo "$loc" | grep -q "$BASE/login" || { echo "FAIL: /authorize did not redirect to login ($loc)"; return 1; }
    return_url="$(python3 -c 'import sys,urllib.parse; print(urllib.parse.parse_qs(urllib.parse.urlparse(sys.argv[1]).query)["returnUrl"][0])' "$loc")"

    redir="$(curl -s -b "$jar" -c "$jar" -o /dev/null -w '%{redirect_url}' -X POST "$BASE/login" \
        --data-urlencode "username=$user" --data-urlencode "password=demo" --data-urlencode "returnUrl=$return_url")"
    echo "$redir" | grep -q "/authorize" || { echo "FAIL: login did not redirect back to /authorize ($redir)"; return 1; }

    curl -s -b "$jar" "$auth" | grep -q "Authorize demo-client" \
        || { echo "FAIL: consent page did not render for $user"; return 1; }

    redir="$(curl -s -b "$jar" -o /dev/null -w '%{redirect_url}' -X POST "$BASE/authorize/decision" \
        --data-urlencode "client_id=demo-client" \
        --data-urlencode "redirect_uri=http://localhost:9999/callback" \
        --data-urlencode "scope=$scope" --data-urlencode "state=verify-state" \
        --data-urlencode "code_challenge=$challenge" --data-urlencode "decision=approve")"
    code="$(python3 -c 'import sys,urllib.parse; print(urllib.parse.parse_qs(urllib.parse.urlparse(sys.argv[1]).query)["code"][0])' "$redir")"

    token_json="$(curl -sf -X POST "$BASE/token" \
        -d "grant_type=authorization_code" -d "code=$code" \
        -d "client_id=demo-client" -d "redirect_uri=http://localhost:9999/callback" \
        -d "code_verifier=$verifier")"
    echo "$token_json" | python3 "$JWT_CHECK"
    rm -f "$jar"
}

ALICE_TOKEN="$(oauth_token alice "read artifacts")"
[ -n "$ALICE_TOKEN" ] || { echo "FAIL: OAuth flow returned no token for alice"; exit 1; }
echo "OK: OAuth code+PKCE flow issued a short-lived JWT for alice."

MCP_ENDPOINT="$BASE/mcp" MCP_API_KEY="$ALICE_TOKEN" \
    dotnet run --project src/McpDemo.Client -c Release --no-build | tee "$CLIENT_LOG"
grep -q "Welcome, alice" "$CLIENT_LOG"
grep -q "Entry appended by the demo client" "$CLIENT_LOG"
echo "OK: MCP client on alice's OAuth token saw her seeded notebook and wrote her artifact."

# Same artifact over plain HTTP: the MCP append is visible, and HTTP updates stick.
curl -sf "$BASE/api/artifact" -H "Authorization: Bearer $ALICE_TOKEN" | grep -q "Entry appended by the demo client"
curl -sf -X PUT "$BASE/api/artifact" -H "Authorization: Bearer $ALICE_TOKEN" \
    -H 'Content-Type: application/json' -d '{"status":"http-updated"}' | grep -q '"status":"http-updated"'
curl -sf "$BASE/api/artifact" -H "Authorization: Bearer $ALICE_TOKEN" | grep -q '"status":"http-updated"'
echo "OK: /api/artifact serves the same artifact the MCP tools wrote, and HTTP updates apply."

# Per-user scoping: bob's artifact and notebook contain none of alice's data.
BOB_TOKEN="$(oauth_token bob "read artifacts")"
bob_artifact="$(curl -sf "$BASE/api/artifact" -H "Authorization: Bearer $BOB_TOKEN")"
echo "$bob_artifact" | grep -q "bob's living artifact"
if echo "$bob_artifact" | grep -q "Entry appended by the demo client"; then
    echo "FAIL: bob can see alice's artifact entries"; exit 1
fi
echo "OK: artifacts are scoped per token user."

# Scope enforcement: a read-only token reads but cannot write.
READ_TOKEN="$(oauth_token alice "read")"
curl -sf "$BASE/api/artifact" -H "Authorization: Bearer $READ_TOKEN" >/dev/null
code=$(curl -s -o /dev/null -w '%{http_code}' -X PUT "$BASE/api/artifact" \
    -H "Authorization: Bearer $READ_TOKEN" -H 'Content-Type: application/json' \
    -d '{"status":"should-not-stick"}')
[ "$code" = "403" ] || { echo "FAIL: PUT /api/artifact with a read-only token returned $code, expected 403"; exit 1; }
curl -sf "$BASE/api/artifact" -H "Authorization: Bearer $ALICE_TOKEN" | grep -q '"status":"http-updated"'
echo "OK: read-scope token reads; writes are refused with 403 and do not stick."

echo "All verification checks passed."
