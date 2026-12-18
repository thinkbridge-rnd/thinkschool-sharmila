<#
Day 4 piece 6: runs the Quotes API in Azure App Service, so App Insights gets PRODUCTION telemetry.
Everything here uses free tiers:
  - App Service plan F1 (Free, Linux)
  - Azure SQL Database with the free offer (serverless; pauses when the free monthly amount is used up)

Run setup-app-insights.ps1 FIRST: this script uses its resource group, Key Vault and App Insights.

  cd week-1\day-4\piece-6\azure
  .\deploy-app-service.ps1
  # optional: also create a login user in the Azure database (see step 8)
  .\deploy-app-service.ps1 -SeedUserEmail "you@example.com" -SeedUserPassword "a long password"

What it creates and how the secrets flow:
  1. Azure SQL server + free database
  2. Two NEW secrets in Key Vault: the SQL connection string and a JWT signing key
     (generated here, never printed, never written to a file)
  3. App Service plan (F1) + web app with a managed identity (the app's own Entra ID account)
  4. That identity gets "Key Vault Secrets User" (read-only) on the vault
  5. App settings: KeyVault__VaultUri (the app reads the App Insights connection string itself,
     like on your machine) and Key Vault REFERENCES for the SQL connection string and JWT key
     (App Service reads those two from the vault before the app starts)
  6. dotnet publish + zip deploy
  7. Waits until https://<app>.azurewebsites.net/api/quotes answers

It can be run again: existing resources are kept, and the code is published again.
#>
param(
    [string]$Location = "centralindia",
    [string]$ResourceGroup = "rg-quotes-api",
    [string]$KeyVaultName = "kv-quotes-sharmila",

    # These two become public host names, so they must be unique in all of Azure. Change them if taken.
    [string]$AppName = "app-quotes-sharmila",
    [string]$SqlServerName = "sql-quotes-sharmila",

    # Some regions do not accept new SQL servers on free subscriptions. If step 1 fails with
    # "location is not accepting creation", run again with e.g. -SqlLocation southindia.
    [string]$SqlLocation = $Location,

    [string]$PlanName = "plan-quotes-free",
    [string]$DatabaseName = "quotesdb",
    [string]$SqlAdminUser = "quotesadmin",

    # Optional: creates this login user in the Azure database (there is no sign-up endpoint).
    [string]$SeedUserEmail,
    [string]$SeedUserPassword
)

$ErrorActionPreference = "Stop"

function Invoke-Az {
    $output = & az @args
    if ($LASTEXITCODE -ne 0) {
        throw "az $($args -join ' ') failed (exit code $LASTEXITCODE)."
    }
    return $output
}

# For "does this already exist?" checks: returns the output, or $null when az fails (e.g. not found).
# Windows PowerShell 5.1 turns a native program's error text into a terminating error when
# $ErrorActionPreference is "Stop" and stderr is redirected, so it is relaxed just for this call.
function Get-AzOrNull {
    $previous = $ErrorActionPreference
    $ErrorActionPreference = "Continue"
    try {
        $output = & az @args 2>$null
        if ($LASTEXITCODE -ne 0) { return $null }
        return $output
    } finally {
        $ErrorActionPreference = $previous
    }
}

# Cryptographically random bytes as hex (works in Windows PowerShell 5.1 and PowerShell 7).
function New-RandomHex([int]$byteCount) {
    $bytes = New-Object byte[] $byteCount
    $rng = [System.Security.Cryptography.RandomNumberGenerator]::Create()
    $rng.GetBytes($bytes)
    $rng.Dispose()
    return -join ($bytes | ForEach-Object { $_.ToString("x2") })
}

function New-RandomBase64([int]$byteCount) {
    $bytes = New-Object byte[] $byteCount
    $rng = [System.Security.Cryptography.RandomNumberGenerator]::Create()
    $rng.GetBytes($bytes)
    $rng.Dispose()
    return [Convert]::ToBase64String($bytes)
}

function Test-SecretExists([string]$name) {
    $id = Get-AzOrNull keyvault secret show --vault-name $KeyVaultName --name $name --query id -o tsv
    return [bool]$id
}

# Secret names use single "-" on purpose: the API loads EVERY vault secret into its configuration,
# and "--" would turn into ":". "Prod-Sql-ConnectionString" stays a harmless, unused key, so on your
# machine the API keeps using YOUR local database, not the Azure one.
$sqlSecretName = "Prod-Sql-ConnectionString"
$jwtSecretName = "Prod-Jwt-SigningKey"
$projectDir = Join-Path $PSScriptRoot "..\QuotesApi"
$publishDir = Join-Path $env:TEMP "quotes-api-publish"
$zipPath = Join-Path $env:TEMP "quotes-api.zip"

Write-Host "Signed in as:" -ForegroundColor Cyan
Invoke-Az account show --query "{subscription:name, user:user.name}" -o table

$vaultUri = Invoke-Az keyvault show --name $KeyVaultName --resource-group $ResourceGroup --query properties.vaultUri -o tsv
$vaultId = Invoke-Az keyvault show --name $KeyVaultName --resource-group $ResourceGroup --query id -o tsv
foreach ($ns in "Microsoft.Sql", "Microsoft.Web") {
    Invoke-Az provider register --namespace $ns --wait | Out-Null
}

# ---------------------------------------------------------------------------------------------
Write-Host "`n[1/8] Azure SQL server $SqlServerName and free database $DatabaseName..." -ForegroundColor Cyan
# The admin password is generated here and only ever stored in Key Vault (inside the connection string).
# On a re-run it is NOT changed: App Service caches Key Vault values, so a new password could leave
# the running app with an old one.
$existingServer = Get-AzOrNull sql server show --name $SqlServerName --resource-group $ResourceGroup --query id -o tsv
$sqlConnectionString = $null
if ($existingServer -and (Test-SecretExists $sqlSecretName)) {
    $sqlConnectionString = Invoke-Az keyvault secret show --vault-name $KeyVaultName --name $sqlSecretName --query value -o tsv
} else {
    # Hex + "Aa1!" meets Azure SQL's rules (upper case, lower case, digit, symbol).
    $sqlPassword = (New-RandomHex 16) + "Aa1!"
    if ($existingServer) {
        Invoke-Az sql server update --name $SqlServerName --resource-group $ResourceGroup --admin-password $sqlPassword -o none
    } else {
        Invoke-Az sql server create --name $SqlServerName --resource-group $ResourceGroup --location $SqlLocation `
            --admin-user $SqlAdminUser --admin-password $sqlPassword -o none
    }
    # Connect Timeout=60: a paused serverless database needs up to a minute to wake up.
    $sqlConnectionString = "Server=tcp:$SqlServerName.database.windows.net,1433;Initial Catalog=$DatabaseName;" +
        "User ID=$SqlAdminUser;Password=$sqlPassword;Encrypt=True;TrustServerCertificate=False;Connect Timeout=60;"
    Invoke-Az keyvault secret set --vault-name $KeyVaultName --name $sqlSecretName --value $sqlConnectionString -o none
}

# 0.0.0.0 - 0.0.0.0 is Azure's special rule for "allow Azure services" (our App Service).
Invoke-Az sql server firewall-rule create --resource-group $ResourceGroup --server $SqlServerName `
    --name AllowAzureServices --start-ip-address 0.0.0.0 --end-ip-address 0.0.0.0 -o none

$existingDb = Get-AzOrNull sql db show --name $DatabaseName --server $SqlServerName --resource-group $ResourceGroup --query id -o tsv
if (-not $existingDb) {
    # The free offer: serverless General Purpose, up to 100,000 vCore seconds + 32 GB per month at no cost.
    # AutoPause = when the free amount is used up, the database pauses until next month (never bills).
    Invoke-Az sql db create --name $DatabaseName --server $SqlServerName --resource-group $ResourceGroup `
        --edition GeneralPurpose --compute-model Serverless --family Gen5 --capacity 2 `
        --use-free-limit true --free-limit-exhaustion-behavior AutoPause -o none
}

# ---------------------------------------------------------------------------------------------
Write-Host "[2/8] JWT signing key in Key Vault..." -ForegroundColor Cyan
# The JWT key is only created once: a new key would log everybody out.
if (-not (Test-SecretExists $jwtSecretName)) {
    Invoke-Az keyvault secret set --vault-name $KeyVaultName --name $jwtSecretName --value (New-RandomBase64 32) -o none
}

# ---------------------------------------------------------------------------------------------
Write-Host "[3/8] App Service plan $PlanName (F1 Free, Linux) and web app $AppName..." -ForegroundColor Cyan
Invoke-Az appservice plan create --name $PlanName --resource-group $ResourceGroup --location $Location `
    --sku F1 --is-linux -o none
$existingApp = Get-AzOrNull webapp show --name $AppName --resource-group $ResourceGroup --query id -o tsv
if (-not $existingApp) {
    # If .NET 10 is not accepted, list the names with: az webapp list-runtimes --os linux
    Invoke-Az webapp create --name $AppName --resource-group $ResourceGroup --plan $PlanName `
        --runtime "DOTNETCORE:10.0" -o none
}

# ---------------------------------------------------------------------------------------------
Write-Host "[4/8] Managed identity + read access to Key Vault..." -ForegroundColor Cyan
$principalId = Invoke-Az webapp identity assign --name $AppName --resource-group $ResourceGroup --query principalId -o tsv
$hasRole = Invoke-Az role assignment list --assignee $principalId --scope $vaultId `
    --role "Key Vault Secrets User" --query "[].id" -o tsv
if (-not $hasRole) {
    Invoke-Az role assignment create --assignee-object-id $principalId --assignee-principal-type ServicePrincipal `
        --role "Key Vault Secrets User" --scope $vaultId -o none
    Write-Host "      Waiting 60 seconds for the new role to take effect..."
    Start-Sleep -Seconds 60
}

# ---------------------------------------------------------------------------------------------
Write-Host "[5/8] App settings (no secret values, only where to find them)..." -ForegroundColor Cyan
# Written to a JSON file because cmd/PowerShell would mangle the "@Microsoft.KeyVault(...)" values.
# "__" in a setting name is ":" in .NET configuration (KeyVault__VaultUri -> KeyVault:VaultUri).
$settings = @(
    @{ name = "KeyVault__VaultUri"; value = $vaultUri; slotSetting = $false },
    @{ name = "ConnectionStrings__Quotes"; value = "@Microsoft.KeyVault(SecretUri=$($vaultUri)secrets/$sqlSecretName/)"; slotSetting = $false },
    @{ name = "Jwt__SigningKey"; value = "@Microsoft.KeyVault(SecretUri=$($vaultUri)secrets/$jwtSecretName/)"; slotSetting = $false }
)
$settingsFile = Join-Path $env:TEMP "quotes-appsettings.json"
ConvertTo-Json -InputObject $settings | Set-Content -Path $settingsFile -Encoding ASCII
Invoke-Az webapp config appsettings set --name $AppName --resource-group $ResourceGroup --settings "@$settingsFile" -o none
Remove-Item $settingsFile

# ---------------------------------------------------------------------------------------------
Write-Host "[6/8] dotnet publish + deploy..." -ForegroundColor Cyan
if (Test-Path $publishDir) { Remove-Item $publishDir -Recurse -Force }
dotnet publish $projectDir -c Release -o $publishDir
if ($LASTEXITCODE -ne 0) { throw "dotnet publish failed." }
# Not Compress-Archive: in Windows PowerShell 5.1 it writes "\" between folder names inside the zip.
# App Service runs on Linux, where only "/" is a folder separator, so it rejects or breaks that zip.
# This builds the zip by hand with "/" in every path.
Add-Type -AssemblyName System.IO.Compression, System.IO.Compression.FileSystem
if (Test-Path $zipPath) { Remove-Item $zipPath -Force }
$zip = [System.IO.Compression.ZipFile]::Open($zipPath, [System.IO.Compression.ZipArchiveMode]::Create)
Push-Location $publishDir
try {
    Get-ChildItem -Path . -Recurse -File | ForEach-Object {
        # ".\runtimes\win\x.dll" -> "runtimes/win/x.dll"
        $entryName = (Resolve-Path -LiteralPath $_.FullName -Relative).Substring(2).Replace("\", "/")
        [System.IO.Compression.ZipFileExtensions]::CreateEntryFromFile(
            $zip, $_.FullName, $entryName, [System.IO.Compression.CompressionLevel]::Optimal) | Out-Null
    }
} finally {
    Pop-Location
    $zip.Dispose()
}
Invoke-Az webapp deploy --name $AppName --resource-group $ResourceGroup --src-path $zipPath --type zip -o none
Remove-Item $zipPath

# ---------------------------------------------------------------------------------------------
$baseUrl = "https://$AppName.azurewebsites.net"
Write-Host "[7/8] Waiting for $baseUrl/api/quotes (first start can take a few minutes)..." -ForegroundColor Cyan
$ok = $false
for ($i = 1; $i -le 20 -and -not $ok; $i++) {
    try {
        $response = Invoke-WebRequest -Uri "$baseUrl/api/quotes" -UseBasicParsing -TimeoutSec 60
        $ok = $response.StatusCode -eq 200
    } catch {
        Write-Host "      not ready yet ($i/20)..."
        Start-Sleep -Seconds 15
    }
}
if (-not $ok) {
    Write-Host "The app did not answer. Check: Azure portal > $AppName > Log stream, then run this script again." -ForegroundColor Yellow
}

# ---------------------------------------------------------------------------------------------
if ($SeedUserEmail -and $SeedUserPassword) {
    Write-Host "[8/8] Creating login user $SeedUserEmail in the Azure database..." -ForegroundColor Cyan
    # There is no sign-up endpoint, and DevUserSeeder only runs in Development (on purpose).
    # So the published app is started ONCE on this machine, in Development, pointed at the Azure
    # database: it seeds the user there and is stopped again. Production itself never seeds.
    $myIp = (Invoke-RestMethod -Uri "https://api.ipify.org").ToString().Trim()
    Invoke-Az sql server firewall-rule create --resource-group $ResourceGroup --server $SqlServerName `
        --name SeedFromMyMachine --start-ip-address $myIp --end-ip-address $myIp -o none

    $env:ASPNETCORE_ENVIRONMENT = "Development"
    $env:ASPNETCORE_URLS = "http://localhost:5199"
    $env:ConnectionStrings__Quotes = $sqlConnectionString
    $env:SeedUser__Email = $SeedUserEmail
    $env:SeedUser__Password = $SeedUserPassword
    $process = Start-Process -FilePath "dotnet" -ArgumentList "QuotesApi.dll" -WorkingDirectory $publishDir -PassThru -NoNewWindow
    try {
        $seeded = $false
        for ($i = 1; $i -le 20 -and -not $seeded; $i++) {
            Start-Sleep -Seconds 5
            try {
                $seeded = (Invoke-WebRequest -Uri "http://localhost:5199/api/quotes" -UseBasicParsing -TimeoutSec 30).StatusCode -eq 200
            } catch { }
        }
        if (-not $seeded) { Write-Host "The local run did not start; the user was not created." -ForegroundColor Yellow }
    } finally {
        Stop-Process -Id $process.Id -Force -ErrorAction SilentlyContinue
        foreach ($name in "ASPNETCORE_ENVIRONMENT", "ASPNETCORE_URLS", "ConnectionStrings__Quotes", "SeedUser__Email", "SeedUser__Password") {
            Remove-Item "Env:$name" -ErrorAction SilentlyContinue
        }
        # Close the database to this machine again.
        Invoke-Az sql server firewall-rule delete --resource-group $ResourceGroup --server $SqlServerName `
            --name SeedFromMyMachine -o none
    }
} else {
    Write-Host "[8/8] Skipped: no -SeedUserEmail / -SeedUserPassword (log in with an Entra token instead)." -ForegroundColor Cyan
}

if (Test-Path $publishDir) { Remove-Item $publishDir -Recurse -Force }

Write-Host "`nDone." -ForegroundColor Green
Write-Host "API:  $baseUrl/api/quotes"
Write-Host "Send some requests (login, then POST /api/quotes), wait 2-5 minutes,"
Write-Host "then run the queries in queries.kql in App Insights > Logs."
