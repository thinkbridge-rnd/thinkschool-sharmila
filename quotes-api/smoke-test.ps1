<#
Day 5 piece 7: smoke test of the DEPLOYED Quotes API.

It calls every endpoint on the live URL, in the order a real client would use them:
public reads -> login -> create a quote -> use it in a collection -> refresh/logout -> delete it.
Each call has an expected status code. The script prints PASS/FAIL per call, writes the result
table to smoke-test-results.md and ends with exit code 1 if anything failed.

It creates ONE quote (deleted again at the end) and ONE collection (there is no delete endpoint
for collections, so it stays). Tokens and the password are never printed or written to the file.

Week 3 day 5: the calls go through QuotesProxy, exactly like the website does. The API itself must
refuse every direct call without the proxy's Managed Identity token (401); that is tested first.

"Delete someone else's quote" is skipped unless you pass -OtherQuoteId. The script used to pick a
quote by itself, but that quote belonged to the smoke-test user, so it was really deleted.
Pass the id of a quote that you KNOW belongs to another user.

Before the first run (once), so the deployed API has a user to log in with:
  azd env set SEED_USER_EMAIL "smoke@quotes.test"
  azd env set SEED_USER_PASSWORD "<a long random password>"
  azd up

Run it from PowerShell, in the folder quotes-api:
  .\smoke-test.ps1                    # URLs, email and password are read from the azd environment
  .\smoke-test.ps1 -BaseUrl https://<proxy>.azurecontainerapps.io -ApiUrl https://<api>.azurecontainerapps.io

Works in Windows PowerShell 5.1 and PowerShell 7. It uses HttpClient instead of
Invoke-WebRequest, because Invoke-WebRequest in 5.1 throws on every 4xx/5xx and hides the body.
#>
param(
    [string]$BaseUrl,          # the proxy
    [string]$ApiUrl,           # the API itself, only for the "must be refused" checks
    [int]$OtherQuoteId = 0,    # a quote of ANOTHER user; 0 = skip that check
    [string]$Email,
    [string]$Password,
    [string]$ResultsFile = "smoke-test-results.md"
)

$ErrorActionPreference = "Stop"

# azd prints "Update available" as an error message, which made Get-AzdValue return nothing.
$env:AZD_SKIP_UPDATE_CHECK = "true"

# Reads a value that azd saved in .azure/<env>/.env. Returns $null when it is not there.
function Get-AzdValue([string]$Name) {
    try {
        $value = azd env get-value $Name 2>$null
        if ($LASTEXITCODE -eq 0 -and $value) { return "$value".Trim() }
    } catch { }
    return $null
}

if (-not $BaseUrl)  { $BaseUrl  = Get-AzdValue "SERVICE_PROXY_URI" }
if (-not $ApiUrl)   { $ApiUrl   = Get-AzdValue "SERVICE_API_URI" }
if (-not $Email)    { $Email    = Get-AzdValue "SEED_USER_EMAIL" }
if (-not $Password) { $Password = Get-AzdValue "SEED_USER_PASSWORD" }

if (-not $BaseUrl -or -not $ApiUrl) { throw "No URL. Pass -BaseUrl and -ApiUrl, or run the script in the folder where 'azd up' was run." }
if (-not $Email -or -not $Password) {
    throw "No smoke-test user. Run 'azd env set SEED_USER_EMAIL ...' and 'azd env set SEED_USER_PASSWORD ...', then 'azd up'."
}
$BaseUrl = $BaseUrl.TrimEnd("/")
$ApiUrl = $ApiUrl.TrimEnd("/")

Add-Type -AssemblyName System.Net.Http
$client = [System.Net.Http.HttpClient]::new()
# Long timeout: the app scales to 0 replicas and the serverless SQL database pauses when idle,
# so the first call can take close to a minute.
$client.Timeout = [TimeSpan]::FromSeconds(120)

$results = New-Object System.Collections.Generic.List[object]

# Sends one request and returns status, body text, parsed JSON, Location header and time taken.
function Send-Request([string]$Method, [string]$Path, $Body = $null, [string]$Token = $null,
    [string]$Root = $BaseUrl, [string]$ProxyToken = $null) {
    $request = [System.Net.Http.HttpRequestMessage]::new([System.Net.Http.HttpMethod]::new($Method), "$Root$Path")
    if ($ProxyToken) { $request.Headers.Add("X-Proxy-Token", $ProxyToken) }
    if ($Token) {
        $request.Headers.Authorization = [System.Net.Http.Headers.AuthenticationHeaderValue]::new("Bearer", $Token)
    }
    if ($null -ne $Body) {
        $json = if ($Body -is [string]) { $Body } else { $Body | ConvertTo-Json -Compress -Depth 5 }
        $request.Content = [System.Net.Http.StringContent]::new($json, [Text.Encoding]::UTF8, "application/json")
    }

    $watch = [Diagnostics.Stopwatch]::StartNew()
    $location = $null
    try {
        $response = $client.SendAsync($request).GetAwaiter().GetResult()
        $status = [int]$response.StatusCode
        $text = $response.Content.ReadAsStringAsync().GetAwaiter().GetResult()
        if ($response.Headers.Location) { $location = "$($response.Headers.Location)" }
    } catch {
        # No HTTP answer at all (DNS, TLS, timeout): status 0 and the error as the text.
        $status = 0
        $text = $_.Exception.GetBaseException().Message
    }
    $watch.Stop()

    $parsed = $null
    if ($text) { try { $parsed = $text | ConvertFrom-Json } catch { } }

    [pscustomobject]@{ Status = $status; Text = $text; Json = $parsed; Location = $location; Ms = $watch.ElapsedMilliseconds }
}

# One smoke-test step: send the request, compare the status code, then run the optional
# extra check. $Check gets the response and returns a problem text, or nothing when all is fine.
function Test-Step {
    param(
        [string]$Name, [string]$Method, [string]$Path, [int]$Expect,
        $Body = $null, [string]$Token = $null, [scriptblock]$Check = $null,
        [string]$Root = $BaseUrl, [string]$ProxyToken = $null
    )
    $r = Send-Request $Method $Path $Body $Token $Root $ProxyToken
    $ok = $r.Status -eq $Expect
    $note = ""

    if (-not $ok) {
        $short = "$($r.Text)"
        if ($short.Length -gt 150) { $short = $short.Substring(0, 150) + "..." }
        $note = "expected $Expect, got $($r.Status). $short"
    } elseif ($Check) {
        try { $problem = & $Check $r } catch { $problem = "check failed: $($_.Exception.Message)" }
        if ($problem) { $ok = $false; $note = "$problem" }
    }

    Add-Result $Name $Method $Path $Expect $r.Status $r.Ms ($(if ($ok) { "PASS" } else { "FAIL" })) $note
    return $r
}

function Add-Result($Name, $Method, $Path, $Expect, $Status, $Ms, $Result, $Note) {
    $results.Add([pscustomobject]@{
        No = $results.Count + 1; Name = $Name; Method = $Method; Path = $Path
        Expect = $Expect; Status = $Status; Ms = $Ms; Result = $Result; Note = $Note
    })
    $color = switch ($Result) { "PASS" { "Green" } "FAIL" { "Red" } default { "Yellow" } }
    Write-Host ("{0,2}. {1,-4} {2,-6} {3,-45} {4,3} -> {5,3} {6,6} ms  {7}" -f `
        $results.Count, $Result, $Method, $Path, $Expect, $Status, $Ms, $Name) -ForegroundColor $color
    if ($Note) { Write-Host "      $Note" -ForegroundColor $color }
}

function Skip-Step($Name, $Method, $Path, $Reason) {
    Add-Result $Name $Method $Path "-" "-" 0 "SKIP" $Reason
}

# A token that LOOKS like an Entra ID token (its "iss" is our Entra tenant) but is not signed.
# The API sends it to the Entra scheme, which downloads Microsoft's signing keys through the
# Polly-protected HttpClient (piece 6) and then rejects the token: the expected answer is 401.
function New-FakeEntraToken {
    function ConvertTo-Base64Url([string]$text) {
        [Convert]::ToBase64String([Text.Encoding]::UTF8.GetBytes($text)).TrimEnd("=").Replace("+", "-").Replace("/", "_")
    }
    $issuer = "https://login.microsoftonline.com/896b4dab-da04-4987-83bf-dc75bf0130b4/v2.0"
    $expires = [DateTimeOffset]::UtcNow.AddMinutes(10).ToUnixTimeSeconds()
    $header = ConvertTo-Base64Url '{"alg":"RS256","typ":"JWT"}'
    $payload = ConvertTo-Base64Url "{`"iss`":`"$issuer`",`"aud`":`"$(Get-AzdValue 'API_CLIENT_ID')`",`"exp`":$expires}"
    return "$header.$payload.not-a-real-signature"
}

$runId = [DateTime]::UtcNow.ToString("yyyy-MM-ddTHH:mm:ssZ")
$missingId = 999999999
Write-Host "Smoke test of $BaseUrl ($runId)`n" -ForegroundColor Cyan

# ---------- 0. The API itself, without the proxy ----------
Write-Host "Direct calls to the API ($ApiUrl)" -ForegroundColor Cyan
Test-Step "API: health check (wakes the API up)" GET "/health" 200 -Root $ApiUrl -Check {
    param($r) if ($r.Text -ne "Healthy") { "body is '$($r.Text)', expected 'Healthy'" }
} | Out-Null
Test-Step "API: read quotes without a proxy token" GET "/api/quotes" 401 -Root $ApiUrl | Out-Null
Test-Step "API: read quotes with a forged proxy token" GET "/api/quotes" 401 -Root $ApiUrl -ProxyToken (New-FakeEntraToken) | Out-Null

# ---------- 1. Public endpoints (no token) ----------
Write-Host "`nPublic endpoints, through the proxy" -ForegroundColor Cyan
Test-Step "Proxy: health check" GET "/health" 200 -Check {
    param($r) if ($r.Text -ne "Healthy") { "body is '$($r.Text)', expected 'Healthy'" }
} | Out-Null
Test-Step "List quotes, default paging" GET "/api/quotes" 200 -Check {
    param($r) if ($r.Json.page -ne 1 -or $r.Json.size -ne 10 -or $null -eq $r.Json.totalCount) { "paged shape is wrong: $($r.Text)" }
} | Out-Null
Test-Step "List quotes, page 1 size 5" GET "/api/quotes?page=1&size=5" 200 -Check {
    param($r) if (@($r.Json.items).Count -gt 5) { "more than 5 items" }
} | Out-Null
Test-Step "Paging: page 0 is rejected" GET "/api/quotes?page=0&size=5" 400 | Out-Null
Test-Step "Paging: size 101 is rejected" GET "/api/quotes?page=1&size=101" 400 | Out-Null
Test-Step "Quote that does not exist" GET "/api/quotes/$missingId" 404 | Out-Null
Test-Step "Collection that does not exist" GET "/api/collections/$missingId" 404 | Out-Null
Test-Step "Quotes of a collection that does not exist" GET "/api/collections/$missingId/quotes" 404 | Out-Null

# ---------- 2. Login ----------
Write-Host "`nLogin" -ForegroundColor Cyan
Test-Step "Login with empty body" POST "/api/auth/login" 400 -Body @{} | Out-Null
Test-Step "Login with a wrong password" POST "/api/auth/login" 401 -Body @{ email = $Email; password = "wrong-$([Guid]::NewGuid())" } | Out-Null
$login = Test-Step "Login with the smoke-test user" POST "/api/auth/login" 200 -Body @{ email = $Email; password = $Password } -Check {
    param($r)
    if (-not $r.Json.access_token -or -not $r.Json.refresh_token -or $r.Json.expires_in -le 0) { "missing access_token, refresh_token or expires_in" }
}
$token = if ($login.Status -eq 200) { $login.Json.access_token } else { $null }
$refresh1 = if ($login.Status -eq 200) { $login.Json.refresh_token } else { $null }

# ---------- 3. Writes without a valid token: always 401 ----------
Write-Host "`nWrites without a valid token" -ForegroundColor Cyan
$newQuote = @{ author = "Smoke Test"; text = "Smoke test quote $runId" }
Test-Step "Create quote without a token" POST "/api/quotes" 401 -Body $newQuote | Out-Null
Test-Step "Create quote with a garbage token" POST "/api/quotes" 401 -Body $newQuote -Token "not-a-jwt" | Out-Null
Test-Step "Create quote with an unsigned Entra-style token" POST "/api/quotes" 401 -Body $newQuote -Token (New-FakeEntraToken) | Out-Null
Test-Step "Create collection without a token" POST "/api/collections" 401 -Body @{ name = "Smoke"; ownerId = "smoke" } | Out-Null

if (-not $token) {
    Skip-Step "Everything that needs a token" "-" "-" "login failed, so the write endpoints could not be tested"
} else {
    # ---------- 4. Quotes with a token ----------
    Write-Host "`nQuotes with a token" -ForegroundColor Cyan
    Test-Step "Create quote with an empty author" POST "/api/quotes" 400 -Body @{ author = ""; text = "x" } -Token $token | Out-Null
    $created = Test-Step "Create quote" POST "/api/quotes" 201 -Body $newQuote -Token $token -Check {
        param($r)
        if (-not $r.Json.id) { "no id in the response" }
        elseif ($r.Location -notlike "*/api/quotes/$($r.Json.id)") { "Location header is '$($r.Location)'" }
    }
    $quoteId = if ($created.Status -eq 201) { $created.Json.id } else { $null }

    if ($quoteId) {
        Test-Step "Read the new quote back" GET "/api/quotes/$quoteId" 200 -Check {
            param($r) if ($r.Json.author -ne $newQuote.author -or $r.Json.text -ne $newQuote.text) { "author/text do not match what was sent" }
        } | Out-Null
    }

    # Someone else's quote: deleting it must give 403. The API does not tell who owns a quote, so
    # the script cannot choose one by itself: if it chose wrong, a real quote would be deleted.
    if ($OtherQuoteId -gt 0) {
        Test-Step "Delete someone else's quote" DELETE "/api/quotes/$OtherQuoteId" 403 -Token $token | Out-Null
    } else {
        Skip-Step "Delete someone else's quote" DELETE "/api/quotes/{id}" "no -OtherQuoteId given (the automated tests check this rule)"
    }

    # ---------- 5. Collections ----------
    Write-Host "`nCollections" -ForegroundColor Cyan
    Test-Step "Create collection with a 2-letter name" POST "/api/collections" 400 -Body @{ name = "ab"; ownerId = "smoke-test" } -Token $token | Out-Null
    $collection = Test-Step "Create collection" POST "/api/collections" 201 -Body @{ name = "Smoke $runId"; ownerId = "smoke-test" } -Token $token -Check {
        param($r) if (-not $r.Json.id) { "no id in the response" }
    }
    $collectionId = if ($collection.Status -eq 201) { $collection.Json.id } else { $null }

    if ($collectionId -and $quoteId) {
        $path = "/api/collections/$collectionId/quotes/$quoteId"
        Test-Step "Add the quote to the collection" POST $path 200 -Token $token -Check {
            param($r) if (@($r.Json.items).Count -ne 1) { "collection should have 1 item" }
        } | Out-Null
        Test-Step "Add the same quote again (duplicate)" POST $path 400 -Token $token | Out-Null
        Test-Step "Add a quote that does not exist" POST "/api/collections/$collectionId/quotes/$missingId" 404 -Token $token | Out-Null
        Test-Step "Read the collection" GET "/api/collections/$collectionId" 200 -Check {
            param($r) if (-not (@($r.Json.items) | Where-Object { $_.quoteId -eq $quoteId })) { "the quote is not in the items" }
        } | Out-Null
        Test-Step "Read the collection's quotes" GET "/api/collections/$collectionId/quotes" 200 -Check {
            param($r) if (-not (@($r.Json) | Where-Object { $_.id -eq $quoteId -and $_.text -eq $newQuote.text })) { "the quote is not in the list" }
        } | Out-Null
        Test-Step "Remove the quote from the collection" DELETE $path 204 -Token $token | Out-Null
        Test-Step "Remove it again" DELETE $path 404 -Token $token | Out-Null
    } else {
        Skip-Step "Collection item endpoints" "-" "/api/collections/{id}/quotes/{quoteId}" "no quote or no collection was created"
    }

    # ---------- 6. Refresh tokens and logout ----------
    Write-Host "`nRefresh and logout" -ForegroundColor Cyan
    Test-Step "Refresh with empty body" POST "/api/auth/refresh" 400 -Body @{} | Out-Null
    $refreshed = Test-Step "Refresh (token 1 -> token 2)" POST "/api/auth/refresh" 200 -Body @{ refresh_token = $refresh1 } -Check {
        param($r)
        if (-not $r.Json.access_token) { "no new access token" }
        elseif ($r.Json.refresh_token -eq $refresh1) { "the refresh token was not rotated" }
    }
    $refresh2 = if ($refreshed.Status -eq 200) { $refreshed.Json.refresh_token } else { $null }
    # Reusing an old refresh token means it leaked: 401, and the whole chain is revoked.
    Test-Step "Reuse old refresh token 1" POST "/api/auth/refresh" 401 -Body @{ refresh_token = $refresh1 } | Out-Null
    if ($refresh2) {
        Test-Step "Token 2 is revoked after the reuse" POST "/api/auth/refresh" 401 -Body @{ refresh_token = $refresh2 } | Out-Null
    }

    $login2 = Test-Step "Log in again" POST "/api/auth/login" 200 -Body @{ email = $Email; password = $Password }
    if ($login2.Status -eq 200) {
        $token = $login2.Json.access_token
        $refresh3 = $login2.Json.refresh_token
        Test-Step "Logout" POST "/api/auth/logout" 204 -Body @{ refresh_token = $refresh3 } | Out-Null
        Test-Step "Refresh after logout" POST "/api/auth/refresh" 401 -Body @{ refresh_token = $refresh3 } | Out-Null
    }

    # ---------- 7. Delete the quote (clean-up) ----------
    Write-Host "`nDelete" -ForegroundColor Cyan
    if ($quoteId) {
        Test-Step "Delete quote without a token" DELETE "/api/quotes/$quoteId" 401 | Out-Null
        # Uses the access token from the login that was just logged out: logout only revokes the
        # refresh token, the access token works until it expires (at most 15 minutes).
        Test-Step "Delete own quote (access token still valid after logout)" DELETE "/api/quotes/$quoteId" 204 -Token $token | Out-Null
        Test-Step "Delete it again" DELETE "/api/quotes/$quoteId" 404 -Token $token | Out-Null
        Test-Step "Deleted quote is gone" GET "/api/quotes/$quoteId" 404 | Out-Null
    }
}

# ---------- Summary ----------
$passed = @($results | Where-Object Result -eq "PASS").Count
$failed = @($results | Where-Object Result -eq "FAIL").Count
$skipped = @($results | Where-Object Result -eq "SKIP").Count
$timed = @($results | Where-Object { $_.Ms -gt 0 })
$slowest = $timed | Sort-Object Ms -Descending | Select-Object -First 3

Write-Host ""
Write-Host "PASS $passed   FAIL $failed   SKIP $skipped" -ForegroundColor $(if ($failed -eq 0) { "Green" } else { "Red" })
Write-Host "Slowest calls:"
$slowest | ForEach-Object { Write-Host ("  {0,6} ms  {1} {2}" -f $_.Ms, $_.Method, $_.Path) }

# Markdown file with the same table, to commit as evidence. No tokens or passwords in it.
$commit = try { (git rev-parse --short HEAD 2>$null) } catch { "" }
$lines = @(
    "# Smoke test results",
    "",
    "- Proxy URL: $BaseUrl",
    "- API URL: $ApiUrl",
    "- Run at (UTC): $runId",
    "- Git commit: $commit",
    "- PASS $passed, FAIL $failed, SKIP $skipped",
    "",
    "| No | Result | Method | Path | Expected | Got | ms | Step | Note |",
    "|---:|---|---|---|---:|---:|---:|---|---|"
)
foreach ($x in $results) {
    $note = "$($x.Note)".Replace("|", "/").Replace("`r", " ").Replace("`n", " ")
    $lines += "| $($x.No) | $($x.Result) | $($x.Method) | ``$($x.Path)`` | $($x.Expect) | $($x.Status) | $($x.Ms) | $($x.Name) | $note |"
}
$lines | Set-Content -Path $ResultsFile -Encoding UTF8
Write-Host "`nResults written to $ResultsFile"

$client.Dispose()
if ($failed -gt 0) { exit 1 }
