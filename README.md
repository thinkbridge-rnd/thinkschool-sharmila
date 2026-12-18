Folder structure

- `quotes-api/` – the main application (Quotes API). All new pieces change the code here.
- `week-N/day-N/piece-N/` – extra files for each piece: SQL scripts, notes, screenshots.
- `week-N/day-N/DAY_N_LOG.md` – my daily log.
- older pieces (up to week-2 day-4) keep their own full copy of the app in their piece folder.

How to run

1. Open `quotes-api/QuotesApi.slnx` in Visual Studio, or go to `quotes-api` in a terminal.
2. Run the tests: `dotnet test QuotesApi.slnx` (Docker Desktop must be running for the SQL Server tests).
3. CI runs the same build and tests on every push and pull request.
