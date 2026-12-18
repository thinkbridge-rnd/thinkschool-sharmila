# Day 5 piece 6: Polly resilience for HTTP calls - commands used

All commands were run in PowerShell, in the folder `week-1/day-5/piece-6`.

## What changed from piece 5

- The only call this API makes to another service is the Entra ID metadata and key download
  (`https://login.microsoftonline.com/{tenant}/v2.0/.well-known/openid-configuration` and the keys
  it lists). The JwtBearer handler makes it when an Entra token arrives.
- New package `Microsoft.Extensions.Http.Resilience` (built on Polly v8).
- `QuotesApi/Resilience/EntraMetadataResilience.cs` registers the named HttpClient `entra-metadata`
  with `AddResilienceHandler("default", ...)`:
  total timeout 10 s, 3 retries with exponential backoff and jitter, circuit breaker
  (opens at 50% failures over 30 s, at least 5 calls, stays open 30 s), 3 s timeout per try.
  Every retry, timeout and circuit change is logged.
- `AuthExtensions` gives this client to the Entra scheme as `Backchannel`, so the download uses it.
- Unit tests in `Quotes.Tests.Unit/Resilience/EntraMetadataResilienceTests.cs`.

## Add the package

```powershell
dotnet add QuotesApi package Microsoft.Extensions.Http.Resilience
```

## Check the code

```powershell
dotnet build
dotnet test Quotes.Tests.Unit --filter "FullyQualifiedName~Resilience"
dotnet test
```

## See the retries happen (manual check)

Terminal 1, start the API with a wrong Entra address:

```powershell
$env:ASPNETCORE_ENVIRONMENT = "Development"
$env:Entra__Instance = "https://login.microsoftonline.invalid/"
dotnet run --project QuotesApi
```

Terminal 2:

```powershell
.\resilience-demo.ps1
```

Terminal 1 shows `Retry 1 of 3`, `Retry 2 of 3`, `Retry 3 of 3`, then the JwtBearer error, and the
call gets 401. Afterwards remove the wrong address:

```powershell
Remove-Item Env:Entra__Instance
```
