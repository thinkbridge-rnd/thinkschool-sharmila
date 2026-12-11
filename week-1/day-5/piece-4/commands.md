# Day 5 piece 4: Deploy via azd CLI - commands used

All commands were run in PowerShell, in the folder `week-1/day-5/piece-4`.
Secret values are not shown here.

## Check the code

```powershell
dotnet build
dotnet test
```

## Install azd and log in

```powershell
winget install microsoft.azd
azd version
azd auth login
azd auth login --check-status
```

## Create the azd environment

```powershell
azd env new quotes-dev
dotnet user-secrets list --project QuotesApi
azd env set JWT_SIGNING_KEY "<jwt signing key>"
azd env set AZURE_SQL_ADMIN_PASSWORD "<sql admin password>"
```

## Reuse the existing Container Apps environment

The subscription allows only one Container Apps environment, so the app joins the existing one.

```powershell
azd env set CONTAINER_APPS_ENVIRONMENT_NAME "thinkschool-env"
azd env set CONTAINER_APPS_ENVIRONMENT_RESOURCE_GROUP "thinkschool-rg"
azd env set AZURE_LOCATION centralindia
```

## Preview and deploy

```powershell
azd provision --preview
azd up
```

Live URL: https://ca-quotes-cbqpdjthkb5ga.ambitioussea-756ec566.centralindia.azurecontainerapps.io/

## Test the live API

```powershell
curl.exe https://ca-quotes-cbqpdjthkb5ga.ambitioussea-756ec566.centralindia.azurecontainerapps.io/health
curl.exe https://ca-quotes-cbqpdjthkb5ga.ambitioussea-756ec566.centralindia.azurecontainerapps.io/api/quotes
```
