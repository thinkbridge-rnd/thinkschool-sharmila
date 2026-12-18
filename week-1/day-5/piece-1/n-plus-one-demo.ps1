# Day 5 piece 1: fills one collection with quotes, then calls GET /api/collections/{id}/quotes
# a few times, so the traces show up in Jaeger / the Aspire dashboard.
#
# Run the API first (dotnet run in QuotesApi), then in another terminal:
#   .\n-plus-one-demo.ps1 -Email "<seed user email>" -Password "<seed user password>"
# Use the SeedUser email and password from your user-secrets.
# Run with -CollectionId <id> to skip the setup and only call the endpoint again (after the fix).

param(
    [string]$BaseUrl = "http://localhost:5000",
    [string]$Email,
    [string]$Password,
    [int]$QuoteCount = 30,
    [int]$Calls = 5,
    [int]$CollectionId = 0
)

$ErrorActionPreference = "Stop"

if ($CollectionId -eq 0) {
    if (-not $Email -or -not $Password) { throw "Pass -Email and -Password (the seed user from user-secrets)." }

    # 1. Log in to get a token (creating quotes and collections needs quotes.write).
    $login = Invoke-RestMethod -Method Post -Uri "$BaseUrl/api/auth/login" `
        -ContentType "application/json" -Body (@{ email = $Email; password = $Password } | ConvertTo-Json)
    $headers = @{ Authorization = "Bearer $($login.access_token)" }

    # 2. One collection.
    $collection = Invoke-RestMethod -Method Post -Uri "$BaseUrl/api/collections" -Headers $headers `
        -ContentType "application/json" -Body (@{ name = "N+1 demo"; ownerId = "sharmila" } | ConvertTo-Json)
    $CollectionId = $collection.id

    # 3. Many quotes in it (the more items, the more queries the N+1 loop runs).
    for ($i = 1; $i -le $QuoteCount; $i++) {
        $quote = Invoke-RestMethod -Method Post -Uri "$BaseUrl/api/quotes" -Headers $headers `
            -ContentType "application/json" -Body (@{ author = "Author $i"; text = "Demo quote number $i" } | ConvertTo-Json)
        Invoke-RestMethod -Method Post -Uri "$BaseUrl/api/collections/$CollectionId/quotes/$($quote.id)" -Headers $headers | Out-Null
    }
    Write-Host "Created collection $CollectionId with $QuoteCount quotes."
}

# 4. Call the endpoint a few times and print how long each call took.
for ($i = 1; $i -le $Calls; $i++) {
    $time = Measure-Command {
        Invoke-RestMethod -Uri "$BaseUrl/api/collections/$CollectionId/quotes" | Out-Null
    }
    Write-Host ("Call {0}: GET /api/collections/{1}/quotes took {2:N0} ms" -f $i, $CollectionId, $time.TotalMilliseconds)
}

Write-Host "Now open Jaeger (http://localhost:16686) or Aspire (http://localhost:18888), service QuotesApi."
