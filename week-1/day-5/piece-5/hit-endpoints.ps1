<#
Day 5 piece 5: sends some traffic to the deployed Quotes API, so App Insights has requests to show.

Every endpoint that can be called without a token is called several times, plus a few calls that
fail on purpose (404 and 401), so the "requests" table also shows failed requests.

Run it from PowerShell, in the folder week-1/day-5/piece-5:
  .\hit-endpoints.ps1                       # uses the URL that azd saved (SERVICE_API_URI)
  .\hit-endpoints.ps1 -Rounds 20
  .\hit-endpoints.ps1 -BaseUrl https://<your-app>.azurecontainerapps.io

The data shows up in App Insights 2-5 minutes after the calls.
#>
param(
    [string]$BaseUrl,
    [int]$Rounds = 10
)

$ErrorActionPreference = "Stop"

if (-not $BaseUrl) {
    # azd saved the app URL when it deployed. "azd env get-value" reads it from .azure/<env>/.env.
    $BaseUrl = azd env get-value SERVICE_API_URI
    if ($LASTEXITCODE -ne 0 -or -not $BaseUrl) {
        throw "Could not read SERVICE_API_URI from azd. Pass -BaseUrl instead."
    }
    $BaseUrl = "$BaseUrl".Trim()
}
$BaseUrl = $BaseUrl.TrimEnd("/")

# Calls one URL and returns the status code. Windows PowerShell 5.1 throws on 4xx/5xx,
# so the status code is taken from the exception in that case.
function Invoke-Endpoint([string]$Method, [string]$Path, [int]$TimeoutSec = 30) {
    $watch = [System.Diagnostics.Stopwatch]::StartNew()
    try {
        $response = Invoke-WebRequest -Uri "$BaseUrl$Path" -Method $Method -UseBasicParsing `
            -TimeoutSec $TimeoutSec -ContentType "application/json" -Body $(if ($Method -eq "POST") { "{}" })
        $status = [int]$response.StatusCode
    } catch {
        if ($_.Exception.Response) {
            $status = [int]$_.Exception.Response.StatusCode
        } else {
            $status = "error: $($_.Exception.Message)"
        }
    }
    $watch.Stop()
    Write-Host ("{0,-7} {1,-34} {2,-5} {3,6} ms" -f $Method, $Path, $status, $watch.ElapsedMilliseconds)
}

# Wake-up call: the app scales to 0 replicas when idle and the serverless SQL database pauses,
# so the first request can take up to about a minute.
Write-Host "Waking up the app (the first call can be slow)..." -ForegroundColor Cyan
Invoke-Endpoint GET "/health" 120

# Find a real quote id for GET /api/quotes/{id}. Falls back to 1 when there are no quotes.
$quoteId = 1
try {
    $page = Invoke-RestMethod -Uri "$BaseUrl/api/quotes?page=1&size=5" -TimeoutSec 60
    if ($page.items -and $page.items.Count -gt 0) { $quoteId = $page.items[0].id }
} catch {
    Write-Host "Could not read the quote list: $($_.Exception.Message)" -ForegroundColor Yellow
}

Write-Host "`nSending $Rounds rounds of requests to $BaseUrl" -ForegroundColor Cyan
for ($round = 1; $round -le $Rounds; $round++) {
    Write-Host "`nRound $round of $Rounds" -ForegroundColor DarkCyan
    Invoke-Endpoint GET  "/health"
    Invoke-Endpoint GET  "/api/quotes"
    Invoke-Endpoint GET  "/api/quotes?page=1&size=5"
    Invoke-Endpoint GET  "/api/quotes/$quoteId"
    Invoke-Endpoint GET  "/api/collections/1"
    Invoke-Endpoint GET  "/api/collections/1/quotes"
    # Fail on purpose: a quote that does not exist (404) and a create without a token (401).
    Invoke-Endpoint GET  "/api/quotes/999999"
    Invoke-Endpoint POST "/api/quotes"
}

Write-Host "`nDone. Wait 2-5 minutes, then run the query in App Insights > Logs (see queries.kql)." -ForegroundColor Green
