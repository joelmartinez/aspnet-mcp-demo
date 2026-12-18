#requires -Version 7.0
param([ValidateRange(1, 65535)][int]$Port = 5080)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$base = "http://127.0.0.1:$Port"
$casePath = '/api/cases/CASE-1001/investigation'

function Assert-That($Condition, [string]$Message) {
    if (-not $Condition) { throw $Message }
}

function Find-Dotnet {
    $exe = if ($IsWindows) { 'dotnet.exe' } else { 'dotnet' }
    $locations = @($env:DOTNET_ROOT, "$HOME/.dotnet", "$HOME/.dotnet10")
    if ($IsWindows) {
        $locations += "$env:ProgramFiles/dotnet"
    } else {
        $locations += '/usr/local/share/dotnet', '/usr/share/dotnet', '/opt/homebrew/bin'
    }
    $candidates = @(Get-Command $exe -CommandType Application -All -ErrorAction SilentlyContinue |
        ForEach-Object Source)
    foreach ($location in $locations) {
        if ($location) { $candidates += Join-Path $location $exe }
    }
    foreach ($candidate in ($candidates | Select-Object -Unique)) {
        if ($candidate -and (Test-Path -LiteralPath $candidate -PathType Leaf)) {
            $sdks = & $candidate --list-sdks
            if ($LASTEXITCODE -eq 0 -and $sdks -match '^10\.') { return $candidate }
        }
    }
    throw '.NET 10 SDK not found. Install it or set DOTNET_ROOT to its directory.'
}

function New-HttpClient {
    $handler = [Net.Http.HttpClientHandler]::new()
    $handler.AllowAutoRedirect = $false
    $handler.UseProxy = $false
    $client = [Net.Http.HttpClient]::new($handler)
    $client.Timeout = [TimeSpan]::FromSeconds(5)
    return $client
}

function Request([string]$Path, [int]$Status = 200, [hashtable]$Options = @{}) {
    $client = if ($Options.ContainsKey('Client')) { $Options.Client } else { $http }
    $method = if ($Options.ContainsKey('Method')) { [Net.Http.HttpMethod]::new($Options.Method) } else { [Net.Http.HttpMethod]::Get }
    $request = [Net.Http.HttpRequestMessage]::new($method, "$base$Path")
    try {
        if ($Options.ContainsKey('Body')) {
            $body = if ($Options.Body -is [hashtable]) { Encode-Form $Options.Body } else { $Options.Body }
            $request.Content = [Net.Http.StringContent]::new($body, [Text.Encoding]::UTF8, $Options.ContentType)
        }
        $response = $client.SendAsync($request).GetAwaiter().GetResult()
        try {
            Assert-That ([int]$response.StatusCode -eq $Status) "$Path returned HTTP $([int]$response.StatusCode); expected $Status."
            $headers = @{}
            foreach ($header in @($response.Headers) + @($response.Content.Headers)) {
                $headers[$header.Key] = @($header.Value)
            }
            return @{ Headers = $headers; Content = $response.Content.ReadAsStringAsync().GetAwaiter().GetResult() }
        } finally {
            $response.Dispose()
        }
    } finally {
        $request.Dispose()
    }
}

function Encode-Form([hashtable]$Values) {
    return ($Values.GetEnumerator() | ForEach-Object {
        "$([uri]::EscapeDataString($_.Key))=$([uri]::EscapeDataString($_.Value))"
    }) -join '&'
}

function Base64Url([byte[]]$Bytes) {
    return [Convert]::ToBase64String($Bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_')
}

function New-DotnetProcess([string]$Dll, [string]$Directory, [string[]]$Arguments, [hashtable]$Environment) {
    $info = [Diagnostics.ProcessStartInfo]::new($dotnet)
    $info.WorkingDirectory = $Directory
    $info.UseShellExecute = $false
    $info.ArgumentList.Add($Dll)
    foreach ($argument in $Arguments) { $info.ArgumentList.Add($argument) }
    foreach ($entry in $Environment.GetEnumerator()) { $info.Environment[$entry.Key] = $entry.Value }
    return $info
}

function Get-DemoToken([string]$User, [string]$Scopes) {
    $session = New-HttpClient
    try {
        $verifier = Base64Url ([Security.Cryptography.RandomNumberGenerator]::GetBytes(48))
        $flow = @{
            client_id = 'verification-harness'
            redirect_uri = 'http://127.0.0.1:9999/callback'
            scope = $Scopes
            state = [guid]::NewGuid().ToString()
            code_challenge = Base64Url ([Security.Cryptography.SHA256]::HashData([Text.Encoding]::ASCII.GetBytes($verifier)))
        }
        $authorize = '/authorize?' + (Encode-Form ($flow + @{ response_type = 'code'; code_challenge_method = 'S256' }))
        $login = [uri]::new([uri]$base, (Request $authorize 302).Headers.Location[0])
        Assert-That ($login.AbsolutePath -eq '/login') 'Authorization did not redirect to demo login.'
        $returnUrl = [System.Web.HttpUtility]::ParseQueryString($login.Query)['returnUrl']
        Assert-That ($returnUrl -eq $authorize) 'Login return URL did not preserve the authorization request.'
        $form = @{ Method = 'Post'; ContentType = 'application/x-www-form-urlencoded'; Client = $session }
        $loggedIn = Request '/login' 302 ($form + @{ Body = @{
            username = $User; password = 'demo'; returnUrl = $returnUrl
        } })
        Assert-That ($loggedIn.Headers.Location[0] -eq $authorize) 'Login did not redirect back to authorization.'
        $consent = Request $authorize 200 @{ Client = $session }
        Assert-That ($consent.Content.Contains('Authorize verification-harness') -and $consent.Content.Contains("<strong>$User</strong>")) `
            "Consent page did not render for $User."
        $approved = Request '/authorize/decision' 302 ($form + @{ Body = ($flow + @{ decision = 'approve' }) })
        $callback = [uri]$approved.Headers.Location[0]
        $query = [System.Web.HttpUtility]::ParseQueryString($callback.Query)
        Assert-That ($callback.GetLeftPart([UriPartial]::Path) -eq $flow.redirect_uri -and
            $query['state'] -eq $flow.state -and $query['code']) 'Authorization callback did not return the expected state and code.'
        $exchange = @{
            Method = 'Post'; ContentType = 'application/x-www-form-urlencoded'
            Body = @{
                grant_type = 'authorization_code'; code = $query['code']; client_id = $flow.client_id
                redirect_uri = $flow.redirect_uri; code_verifier = $verifier
            }
        }
        $token = (Request '/token' 200 $exchange).Content | ConvertFrom-Json
        $replay = (Request '/token' 400 $exchange).Content | ConvertFrom-Json
        Assert-That ($replay.error -eq 'invalid_grant') 'An authorization code was not single-use.'
        $parts = $token.access_token.Split('.')
        Assert-That ($parts.Length -eq 3) 'Expected a JWT access token.'
        $payload = $parts[1].Replace('-', '+').Replace('_', '/')
        $payload = $payload.PadRight($payload.Length + (4 - $payload.Length % 4) % 4, '=')
        $claims = [Text.Encoding]::UTF8.GetString([Convert]::FromBase64String($payload)) | ConvertFrom-Json
        Assert-That ($token.expires_in -eq 600 -and ($claims.exp - $claims.iat) -eq 600 -and
            $token.token_type -eq 'Bearer' -and $token.scope -eq $Scopes -and $claims.sub -eq $User -and
            (@($claims.scope) -join ' ') -eq $Scopes) "Incorrect token lifetime, identity, or scopes for $User."
        Write-Host "OK: OAuth login, consent, S256 PKCE, single-use code and 10-minute JWT ($User; $Scopes)."
        return $token.access_token
    } finally {
        $session.Dispose()
    }
}

function Invoke-Harness([string]$Token, [string[]]$Arguments) {
    $project = Join-Path $root 'src/McpDemo.Client'
    $info = New-DotnetProcess 'bin/Release/net10.0/McpDemo.Client.dll' $project $Arguments @{
        MCP_ENDPOINT = "$base/mcp"; MCP_API_KEY = $Token
    }
    $harness = [Diagnostics.Process]::Start($info)
    try {
        if (-not $harness.WaitForExit(60000)) {
            $harness.Kill($true)
            $harness.WaitForExit()
            throw 'MCP verification harness timed out.'
        }
        Assert-That ($harness.ExitCode -eq 0) "MCP verification harness failed ($($Arguments[0]))."
    } finally {
        $harness.Dispose()
    }
}

$dotnet = Find-Dotnet
& $dotnet build (Join-Path $root 'AspNetMcpDemo.slnx') -c Release --nologo -v q
Assert-That ($LASTEXITCODE -eq 0) 'Release build failed.'

$project = Join-Path $root 'src/McpDemo.Server'
$info = New-DotnetProcess 'bin/Release/net10.0/McpDemo.Server.dll' $project @() @{
    ASPNETCORE_URLS = $base; OAuth__Issuer = $base
}
$info.RedirectStandardOutput = $true
$info.RedirectStandardError = $true
$server = [Diagnostics.Process]::Start($info)
$http = New-HttpClient
$stdout = $server.StandardOutput.ReadToEndAsync()
$stderr = $server.StandardError.ReadToEndAsync()
$passed = $false
try {
    $ready = $false
    for ($i = 0; $i -lt 30; $i++) {
        Assert-That (-not $server.HasExited) 'Verification server exited before becoming ready.'
        try {
            $health = Request '/health'
            $ready = ($health.Content | ConvertFrom-Json).status -eq 'ok'
            if ($ready) { break }
        } catch [System.Net.Http.HttpRequestException] {
            Start-Sleep -Milliseconds 500
        }
    }
    Assert-That ($ready -and -not $server.HasExited) 'Verification server did not become ready.'
    $metadataPath = '/.well-known/oauth-protected-resource'
    $authMetadataPath = '/.well-known/oauth-authorization-server'
    $landing = Request '/'
    $copyBlock = [regex]::Match($landing.Content, '(?s)<pre id="prompt">(?<prompt>.*?)</pre>')
    Assert-That ($landing.Headers.'Content-Type'[0] -like 'text/html*' -and
        $landing.Content.Contains('Copy this to your agent') -and $copyBlock.Success) 'The landing page did not serve its HTML copy block.'
    $prompt = [Net.WebUtility]::HtmlDecode($copyBlock.Groups['prompt'].Value)
    foreach ($required in @(
        'Add this server to your own harness configuration in whatever format your harness uses',
        "MCP endpoint (Streamable HTTP): $base/mcp",
        "$base$metadataPath",
        "$base$authMetadataPath",
        'Required scopes: read and artifacts',
        'alice or bob (password: demo)',
        'ASPNET_MCP_DEMO_KEY=demo-key-change-me',
        'opencode serve --hostname 127.0.0.1 --port 0',
        'opencode mcp list --server',
        'opencode run --server',
        'Verify the connection by listing the server''s tools',
        'Expect exactly seven tools: get_case, search_case_timeline, search_knowledge_base, get_knowledge_article, append_finding, set_investigation_summary, and complete_investigation',
        'Work the assigned support case'
    )) {
        Assert-That ($prompt.Contains($required)) "The landing copy block is missing: $required"
    }
    Write-Host 'OK: anonymous health and self-configuration instructions in the landing copy block.'

    $resource = (Request $metadataPath).Content | ConvertFrom-Json
    $auth = (Request $authMetadataPath).Content | ConvertFrom-Json
    Assert-That ($resource.resource -eq "$base/mcp" -and $resource.authorization_servers -contains $base -and
        $auth.issuer -eq $base -and $auth.authorization_endpoint -eq "$base/authorize" -and
        $auth.token_endpoint -eq "$base/token" -and $auth.code_challenge_methods_supported -contains 'S256') 'Invalid OAuth metadata.'
    $challenge = Request '/mcp' 401 @{
        Method = 'Post'; ContentType = 'application/json'
        Body = '{"jsonrpc":"2.0","id":1,"method":"initialize","params":{}}'
    }
    Assert-That ($challenge.Headers.'WWW-Authenticate'[0] -eq "Bearer resource_metadata=`"$base$metadataPath`", scope=`"read artifacts`"") `
        'MCP did not issue the RFC 9728 challenge.'
    $null = Request $casePath 401
    Write-Host 'OK: OAuth discovery metadata and unauthenticated 401 responses.'

    Invoke-Harness 'demo-key-change-me' @('workflow', 'CASE-1003')
    Invoke-Harness (Get-DemoToken 'alice' 'read artifacts') @('workflow', 'CASE-1001')
    Invoke-Harness (Get-DemoToken 'bob' 'read artifacts') @('isolated', 'CASE-1002', 'CASE-1001')
    Invoke-Harness (Get-DemoToken 'alice' 'read') @('read-only', 'CASE-1001')
    Invoke-Harness (Get-DemoToken 'bob' 'artifacts') @('write-only', 'CASE-1002')
    $passed = $true
    Write-Host 'All verification checks passed.'
} finally {
    if (-not $server.HasExited) { $server.Kill($true) }
    $server.WaitForExit()
    if (-not $passed) {
        Write-Host ($stdout.GetAwaiter().GetResult())
        Write-Host ($stderr.GetAwaiter().GetResult())
    }
    $server.Dispose()
    $http.Dispose()
}
