# Day 5 piece 5: telemetry in Azure - commands used

All commands were run in PowerShell, in the folder `week-1/day-5/piece-5`.
Secret values are not shown here.

## What changed from piece 4

- The deployed app was not sending anything to Azure: the Container App had no App Insights
  connection string, so `UseAzureMonitor` was never turned on.
- `infra/main.bicep` now reads the connection string of the existing App Insights resource
  `appi-quotes-api` (made on Day 4 piece 6, resource group `rg-quotes-api`) and
  `infra/resources.bicep` passes it to the container as the secret environment variable
  `APPLICATIONINSIGHTS_CONNECTION_STRING`.
- `AzureMonitorSetup.GetConnectionString` also reads `APPLICATIONINSIGHTS_CONNECTION_STRING`
  (the Key Vault value still wins when both are set). Unit tests added for it.
- `infra/log-functions.bicep` saves the latency query as the KQL function `EndpointLatency`
  in the Log Analytics workspace behind App Insights.

## Check the code

```powershell
dotnet build
dotnet test
```

## Link the existing App Insights resource

```powershell
az monitor app-insights component show --app appi-quotes-api --resource-group rg-quotes-api --query "{name:name, workspace:workspaceResourceId}" -o table
azd env set APPLICATIONINSIGHTS_NAME "appi-quotes-api"
azd env set APPLICATIONINSIGHTS_RESOURCE_GROUP "rg-quotes-api"
```

## Preview and deploy

```powershell
azd provision --preview
azd up
```

## Check that the container got the variable (name only, the value is a secret)

```powershell
az containerapp show --name <SERVICE_API_NAME> --resource-group rg-quotes-dev --query "properties.template.containers[0].env[].name" -o tsv
```

## Send traffic to the live API

```powershell
.\hit-endpoints.ps1 -Rounds 10
```

## Query in App Insights

Azure portal > Application Insights `appi-quotes-api` > Logs, after 2-5 minutes:

```kusto
requests
| where timestamp > ago(30m)
| summarize count(), p50=percentile(duration, 50), p99=percentile(duration, 99) by name
| order by p99 desc
```

## Saved function

Azure portal > Log Analytics workspace `log-quotes-api` > Logs:

```kusto
EndpointLatency
EndpointLatency(2h)
```
