# Day 5 piece 2: runs the quotes-api:0.1.0 image that "dotnet publish /t:PublishContainer" built.
#
# The app needs two secrets to start: the SQL Server connection string and the JWT signing key.
# On this machine they are in user-secrets, but user-secrets are NOT inside the image (and must
# never be), so this script reads them and passes them to the container as environment variables:
#   ConnectionStrings__Quotes  ->  ConnectionStrings:Quotes   ("__" stands for ":")
#   Jwt__SigningKey            ->  Jwt:SigningKey
# The secret values are never printed.
#
# Inside the container "localhost" is the container itself, not this PC, so a SQL Server
# on this PC is reached through host.docker.internal (a name Docker Desktop provides).
#
# Run from this folder (week-1/day-5/piece-2):  .\run-container.ps1
# Stop the container with Ctrl+C.

param(
    [string]$Image = "quotes-api:0.1.0",
    [int]$Port = 8080
)

$ErrorActionPreference = "Stop"

# 1. Read the user-secrets of the QuotesApi project ("Key = Value" lines).
$secrets = @{}
foreach ($line in (dotnet user-secrets list --project QuotesApi)) {
    $parts = $line -split ' = ', 2
    if ($parts.Count -eq 2) { $secrets[$parts[0].Trim()] = $parts[1].Trim() }
}

$connectionString = $secrets["ConnectionStrings:Quotes"]
$signingKey = $secrets["Jwt:SigningKey"]
if (-not $connectionString) { throw "ConnectionStrings:Quotes is not in the user-secrets of QuotesApi." }
if (-not $signingKey) { throw "Jwt:SigningKey is not in the user-secrets of QuotesApi." }

# 2. LocalDB only works on Windows itself, a Linux container can never connect to it.
if ($connectionString -match '\(localdb\)') {
    throw "The connection string uses LocalDB, which a Linux container cannot reach. Use SQL Server in Docker (or a SQL Server with TCP on port 1433) instead."
}

# 3. Point the server name at this PC instead of the container itself.
$containerConnectionString = $connectionString -replace '(?i)((?:Server|Data Source)\s*=\s*)(?:tcp:)?(?:localhost|127\.0\.0\.1|\(local\)|\.)(?=[,;\\]|$)', '${1}host.docker.internal'

if ($containerConnectionString -eq $connectionString) {
    Write-Host "Note: the server name in the connection string was not changed (it is not localhost)."
} else {
    Write-Host "SQL Server: localhost -> host.docker.internal"
}

# 4. Run the image. --rm removes the stopped container, so the next run starts clean.
Write-Host "docker run --rm -p ${Port}:8080 -e ConnectionStrings__Quotes=*** -e Jwt__SigningKey=*** $Image"
docker run --rm -p "${Port}:8080" `
    -e "ConnectionStrings__Quotes=$containerConnectionString" `
    -e "Jwt__SigningKey=$signingKey" `
    $Image
