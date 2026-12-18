# Week 2 Day 1 (Day 7) piece 1: Joins and CTEs - commands used

All commands are run in PowerShell, in the folder `week-2/day-1/piece-1`.

## What changed from week-1/day-5/piece-7

- `QuotesApi/Models/Quote.cs`: new property `CreatedAt` (UTC), set once in the constructor.
- `QuotesApi/Data/QuotesDbContext.cs`: `CreatedAt` gets the database default `SYSUTCDATETIME()`,
  so quotes that existed before the column was added get the migration time, not 0001-01-01.
- New migration `AddCreatedAtToQuotes` that adds the column.
- New file `joins-ctes.sql` with the Day 7 queries.

## Check which database will be changed

```powershell
cd QuotesApi
dotnet user-secrets list
cd ..
```

## Create the migration and apply it

```powershell
dotnet ef migrations add AddCreatedAtToQuotes --project QuotesApi
dotnet ef database update --project QuotesApi
```

(Program.cs also runs MigrateAsync at startup, so running the app applies it too.)

## Run the app (user-secrets are only loaded in Development)

```powershell
$env:ASPNETCORE_ENVIRONMENT = "Development"
dotnet run --project QuotesApi
```

## Build and test

```powershell
dotnet build
dotnet test
```

## Run the queries

Open `joins-ctes.sql` in VS Code (SQL Server / mssql extension), connect to the
QuotesApi database and run each query (Ctrl + Shift + E).
