# Day 5 piece 7: smoke test of the deployed API - commands used

All commands were run in PowerShell, in the folder `week-1/day-5/piece-7`.

## What changed from piece 6

- The live app was still running piece-5 code (piece 6 was never deployed), so this piece
  deploys the latest code first.
- The deployed API had no user, because `DevUserSeeder` only ran in Development and Azure runs
  as Production. So login, refresh, logout and every write endpoint could not be tested live.
  - New setting `SeedUser:Enabled`. Outside Development the seeder creates the user only when it
    is `true`. It is `false` by default, so nothing changes for a deployment that does not set it.
  - `infra/`: new optional parameters `seedUserEmail` and `seedUserPassword`. When both are set,
    the Container App gets the secret `seed-user-password` and the environment variables
    `SeedUser__Email`, `SeedUser__Password`, `SeedUser__Enabled=true`.
  - Tests in `QuotesApi.Tests/DevUserSeederTests.cs` for Enabled = true and false.
- `smoke-test.ps1` calls every endpoint on the live URL with the expected status code and writes
  `smoke-test-results.md`.

## Check the code

```powershell
dotnet build
dotnet test QuotesApi.Tests --filter "FullyQualifiedName~DevUserSeeder"
dotnet test
```

## Set the smoke-test user and deploy

The `.azure` folder was copied from piece 5, so azd uses the same environment (quotes-dev).
Use a long random password; it is stored in `.azure/quotes-dev/.env`, which is in `.gitignore`.

```powershell
azd env set SEED_USER_EMAIL "smoke@quotes.test"
azd env set SEED_USER_PASSWORD "<long random password>"
azd provision --preview
azd up
```

## Run the smoke test

```powershell
.\smoke-test.ps1
```

The script reads the URL, email and password from azd. It prints PASS/FAIL for every call and
writes `smoke-test-results.md`. Exit code 1 means at least one call failed.

Note: the step "Delete someone else's quote" expects 403. If authorization were broken it would
really (soft) delete that quote, which is exactly what the smoke test is there to catch.

## Check the traces of the smoke run in App Insights

```kusto
EndpointLatency
```
