<#
Day 4 piece 6: creates everything the Quotes API needs for production telemetry, in YOUR Azure subscription.

  1. Resource group
  2. Log Analytics workspace (where App Insights stores its data)
  3. Application Insights resource
  4. Key Vault, and the App Insights connection string saved in it as a secret
     (the connection string is never written in the code or in appsettings.json)
  5. Email action group + alert: average duration of POST /api/quotes > 500 ms over 5 minutes
  6. user-secrets: KeyVault:VaultUri, so the API on this machine reads the vault on startup

Run it from PowerShell, after "az login":
  cd week-1\day-4\piece-6\azure
  .\setup-app-insights.ps1 -AlertEmail "you@example.com"

It can be run again: existing resources are kept or updated, not duplicated.
#>
param(
    [Parameter(Mandatory = $true)]
    [string]$AlertEmail,

    [string]$Location = "centralindia",
    [string]$ResourceGroup = "rg-quotes-api",
    [string]$WorkspaceName = "log-quotes-api",
    [string]$AppInsightsName = "appi-quotes-api",

    # Key Vault names are global across all of Azure (3-24 letters, digits and "-"), so change this if it is taken.
    [string]$KeyVaultName = "kv-quotes-sharmila",

    [int]$ThresholdMs = 500
)

$ErrorActionPreference = "Stop"

# az is a separate program, so a failed az command does not stop the script on its own.
# Every az call goes through this function, which stops at the first error.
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

# Same name as AzureMonitorSetup.ConnectionStringSecretName in the API: "--" becomes ":" in configuration.
$secretName = "ApplicationInsights--ConnectionString"
$alertName = "quotes-post-slow-response"
$actionGroupName = "ag-quotes-email"

Write-Host "Signed in as:" -ForegroundColor Cyan
Invoke-Az account show --query "{subscription:name, user:user.name}" -o table

# The az commands for App Insights and log alerts are extensions; install them without asking.
Invoke-Az config set extension.use_dynamic_install=yes_without_prompt | Out-Null

Write-Host "`n[1/7] Registering resource providers (only slow the first time)..." -ForegroundColor Cyan
foreach ($ns in "Microsoft.OperationalInsights", "Microsoft.Insights", "Microsoft.KeyVault", "Microsoft.AlertsManagement") {
    Invoke-Az provider register --namespace $ns --wait | Out-Null
}

Write-Host "[2/7] Resource group $ResourceGroup..." -ForegroundColor Cyan
Invoke-Az group create --name $ResourceGroup --location $Location -o none

Write-Host "[3/7] Log Analytics workspace $WorkspaceName..." -ForegroundColor Cyan
$workspaceId = Invoke-Az monitor log-analytics workspace create `
    --resource-group $ResourceGroup --workspace-name $WorkspaceName --location $Location `
    --query id -o tsv

Write-Host "[4/7] Application Insights $AppInsightsName..." -ForegroundColor Cyan
Invoke-Az monitor app-insights component create `
    --app $AppInsightsName --resource-group $ResourceGroup --location $Location `
    --kind web --application-type web --workspace $workspaceId -o none
$appInsightsId = Invoke-Az monitor app-insights component show `
    --app $AppInsightsName --resource-group $ResourceGroup --query id -o tsv
$connectionString = Invoke-Az monitor app-insights component show `
    --app $AppInsightsName --resource-group $ResourceGroup --query connectionString -o tsv

Write-Host "[5/7] Key Vault $KeyVaultName and the connection string secret..." -ForegroundColor Cyan
$existingVault = Get-AzOrNull keyvault show --name $KeyVaultName --resource-group $ResourceGroup --query id -o tsv
if (-not $existingVault) {
    # RBAC mode: access is given with Azure roles, not with old-style access policies.
    Invoke-Az keyvault create --name $KeyVaultName --resource-group $ResourceGroup --location $Location `
        --enable-rbac-authorization true -o none
}
$vaultId = Invoke-Az keyvault show --name $KeyVaultName --resource-group $ResourceGroup --query id -o tsv
$vaultUri = Invoke-Az keyvault show --name $KeyVaultName --resource-group $ResourceGroup --query properties.vaultUri -o tsv

# You need a role to write the secret (and the API, signed in as you, needs one to read it).
# "Secrets Officer" = read + write secrets. A deployed app would only get "Key Vault Secrets User" (read).
$myObjectId = Invoke-Az ad signed-in-user show --query id -o tsv
$hasRole = Invoke-Az role assignment list --assignee $myObjectId --scope $vaultId `
    --role "Key Vault Secrets Officer" --query "[].id" -o tsv
if (-not $hasRole) {
    Invoke-Az role assignment create --assignee-object-id $myObjectId --assignee-principal-type User `
        --role "Key Vault Secrets Officer" --scope $vaultId -o none
    Write-Host "      Waiting 60 seconds for the new role to take effect..."
    Start-Sleep -Seconds 60
}

# The value goes straight from App Insights into the vault; it is never printed or saved to a file.
Invoke-Az keyvault secret set --vault-name $KeyVaultName --name $secretName --value $connectionString -o none

Write-Host "[6/7] Email alert: avg duration of POST /api/quotes > $ThresholdMs ms over 5 minutes..." -ForegroundColor Cyan
$actionGroupId = Invoke-Az monitor action-group create --name $actionGroupName --resource-group $ResourceGroup `
    --short-name "quotesmail" --action email "me" $AlertEmail --query id -o tsv

# A log search alert on the "requests" table. Every 5 minutes it looks at the last 5 minutes:
# the average duration (milliseconds) of POST /api/quotes requests. Above the threshold -> email.
# Both names are listed because the route can be reported with or without the trailing "/".
$query = "SlowCreate=requests | where name in ('POST /api/quotes', 'POST /api/quotes/') | project duration"
Invoke-Az monitor scheduled-query create --name $alertName --resource-group $ResourceGroup `
    --scopes $appInsightsId `
    --condition "avg duration from 'SlowCreate' > $ThresholdMs" `
    --condition-query $query `
    --window-size 5m --evaluation-frequency 5m --severity 2 `
    --action-groups $actionGroupId `
    --description "Average response time of POST /api/quotes is above $ThresholdMs ms over the last 5 minutes." -o none

Write-Host "[7/7] user-secrets: KeyVault:VaultUri for the API on this machine..." -ForegroundColor Cyan
$project = Join-Path $PSScriptRoot "..\QuotesApi"
dotnet user-secrets set "KeyVault:VaultUri" $vaultUri --project $project
if ($LASTEXITCODE -ne 0) { throw "dotnet user-secrets set failed." }

Write-Host "`nDone." -ForegroundColor Green
Write-Host "Key Vault:     $vaultUri"
Write-Host "App Insights:  $AppInsightsName (resource group $ResourceGroup)"
Write-Host "Alert:         $alertName -> $AlertEmail"
Write-Host "`nNext: run the API (dotnet run --project ..\QuotesApi), send a few requests, wait 2-5 minutes,"
Write-Host "then open App Insights > Logs in the Azure portal and run the queries in queries.kql."
