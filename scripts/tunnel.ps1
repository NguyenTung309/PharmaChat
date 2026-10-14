# Start ngrok tunnel to the local API and sync Meta:RedirectUri to the public URL.
# ngrok's free plan assigns a fixed dev domain per account, so the URL survives
# restarts — unlike cloudflared quick tunnels, which randomize every launch.
#   .\scripts\tunnel.ps1          - start tunnel, print URL
#   .\scripts\tunnel.ps1 -Patch   - also rewrite Meta:RedirectUri in appsettings.json
#   .\scripts\tunnel.ps1 -Stop    - kill ngrok

param(
    [switch]$Patch,
    [switch]$Stop,
    [int]$Port = 5000
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$settings = Join-Path $root 'src\api\PharmaChat.Api\appsettings.json'
$ngrok = "$env:USERPROFILE\ngrok.exe"

if ($Stop) {
    Get-CimInstance Win32_Process -Filter "Name='ngrok.exe'" |
        ForEach-Object { Stop-Process -Id $_.ProcessId -Force }
    Write-Host "ngrok stopped."
    exit 0
}

if (-not (Test-Path $ngrok)) { $ngrok = (Get-Command ngrok -ErrorAction SilentlyContinue).Source }
if (-not $ngrok) { throw "ngrok not found. Download from https://ngrok.com/download" }

# An authtoken is required even on the free plan — get one at https://dashboard.ngrok.com
# Detect via the config file rather than parsing ngrok's error text, which wraps
# across lines and varies by version.
$config = Join-Path $env:LOCALAPPDATA 'ngrok\ngrok.yml'
if (-not (Test-Path $config)) {
    throw "ngrok has no authtoken. Run:  ngrok config add-authtoken <TOKEN>   (token: https://dashboard.ngrok.com/get-started/your-authtoken)"
}

Write-Host "Starting ngrok -> http://localhost:$Port"
Start-Process -FilePath $ngrok -ArgumentList "http", $Port, "--log", "stdout" -WindowStyle Minimized

# Poll ngrok's local API (port 4040) until the tunnel is up, then read its public URL.
$url = $null
for ($i = 1; $i -le 20; $i++) {
    Start-Sleep -Seconds 1
    try {
        $t = Invoke-RestMethod 'http://127.0.0.1:4040/api/tunnels' -TimeoutSec 2
        $url = ($t.tunnels | Where-Object { $_.proto -eq 'https' }).public_url | Select-Object -First 1
        if ($url) { break }
    } catch { }
}
if (-not $url) { throw "ngrok did not report a URL within 20s. Check the ngrok window for errors." }

$url = $url.TrimEnd('/')
Write-Host ""
Write-Host "  Public URL:  $url"
Write-Host "  Webhook:     $url/api/webhooks/meta"
Write-Host "  OAuth CB:    $url/api/admin/meta/callback"

if ($Patch) {
    # Targeted replace, not a JSON re-serialize — appsettings.json is tracked by
    # git and a full round-trip would rewrite the whole file's formatting.
    $raw = Get-Content $settings -Raw
    $patched = $raw -replace '("RedirectUri"\s*:\s*")[^"]*(")', "`${1}$url/api/admin/meta/callback`${2}"
    if ($patched -ne $raw) {
        Set-Content $settings -Value $patched -NoNewline
        Write-Host "  Patched Meta:RedirectUri in appsettings.json"
        Write-Host "  Restart the API for this to take effect."
    } else {
        Write-Host "  Meta:RedirectUri already points at $url — no change."
    }
}

Write-Host ""
Write-Host "  Set in Facebook > Webhooks:"
Write-Host "    Callback URL:  $url/api/webhooks/meta"
Write-Host "    Verify Token:  $((Get-Content (Join-Path $root '.env') |
        Select-String '^META_WEBHOOK_VERIFY_TOKEN=').Line -replace '^META_WEBHOOK_VERIFY_TOKEN=', '')"
