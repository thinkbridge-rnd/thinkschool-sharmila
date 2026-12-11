<#
Day 5 piece 6: shows the Polly retries in the API console.

The API must be running with a WRONG Entra address, so the metadata download fails:
  $env:ASPNETCORE_ENVIRONMENT = "Development"
  $env:Entra__Instance = "https://login.microsoftonline.invalid/"
  dotnet run --project QuotesApi

(".invalid" is a name that never exists, so every try fails with a network error.)

This script sends a token whose "iss" matches that wrong Entra address. The API sends it to the
Entra scheme, which tries to download the metadata. The token itself is NOT signed: it is never
accepted, it only makes the API call Entra. Every call is expected to end with 401.

Run it from PowerShell, in the folder week-1/day-5/piece-6:
  .\resilience-demo.ps1
  .\resilience-demo.ps1 -Calls 3
#>
param(
    [string]$BaseUrl = "http://localhost:5000",
    [string]$Instance = "https://login.microsoftonline.invalid/",
    [string]$TenantId = "f9c811f3-cca4-46d0-8029-7887ef73e02f",
    [string]$Audience = "a0ac3afb-2d63-4f23-8745-eefeefa30300",
    [int]$Calls = 2
)

$ErrorActionPreference = "Stop"

function ConvertTo-Base64Url([string]$text) {
    [Convert]::ToBase64String([Text.Encoding]::UTF8.GetBytes($text)).TrimEnd("=").Replace("+", "-").Replace("/", "_")
}

$issuer = "$($Instance.TrimEnd('/'))/$TenantId/v2.0"
$expires = [DateTimeOffset]::UtcNow.AddMinutes(10).ToUnixTimeSeconds()
$header = ConvertTo-Base64Url '{"alg":"RS256","typ":"JWT"}'
$payload = ConvertTo-Base64Url "{`"iss`":`"$issuer`",`"aud`":`"$Audience`",`"exp`":$expires}"
$token = "$header.$payload.not-a-real-signature"

for ($i = 1; $i -le $Calls; $i++) {
    $timer = [Diagnostics.Stopwatch]::StartNew()
    try {
        Invoke-WebRequest -UseBasicParsing -Method Post -Uri "$BaseUrl/api/quotes" `
            -Headers @{ Authorization = "Bearer $token" } `
            -ContentType "application/json" -Body '{"text":"demo","author":"demo"}' | Out-Null
        $status = "2xx (not expected)"
    }
    catch {
        $status = [int]$_.Exception.Response.StatusCode
    }
    $timer.Stop()
    Write-Host ("Call {0}: HTTP {1} after {2:N1} s" -f $i, $status, $timer.Elapsed.TotalSeconds)
}

Write-Host "Now look at the API console: one 'Retry n of 3' warning per retry, and an error when it gave up."
