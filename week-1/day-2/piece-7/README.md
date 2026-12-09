# Day 2 · Piece 7: Refresh tokens with rotation and reuse detection

Built on Piece 6 (JWT login).

## What changed

| Requirement | Where |
|---|---|
| Access tokens expire in 15 minutes | `appsettings.json` → `Jwt:AccessTokenMinutes = 15` |
| Refresh tokens last 7 days | `appsettings.json` → `Jwt:RefreshTokenDays = 7` |
| `RefreshTokens` table: `Token (hashed), UserId, ExpiresAt, RevokedAt, ReplacedByToken` | `Models/RefreshToken.cs`, `Data/QuotesDbContext.cs`, migration `AddRefreshTokens` |
| Token stored hashed (SHA-256), never as text | `Auth/TokenService.cs` → `HashRefreshToken` |
| Login mints access + refresh and returns both | `POST /api/auth/login` → `RefreshTokenService.IssueAsync` |
| Refresh: validate (exists, not expired, not revoked), new pair, old one gets `RevokedAt = now` + `ReplacedByToken = new` | `POST /api/auth/refresh` → `RefreshTokenService.RefreshAsync` |
| Logout revokes the refresh token | `POST /api/auth/logout` → `RefreshTokenService.RevokeAsync` |
| Reuse of a replaced token: revoke the whole family, force re-login, log a security event | `RefreshTokenService.RevokeFamilyAsync` (log event id 4001 `RefreshTokenReuseDetected`) |

## How the "family" is found

The table has no family column. Every refresh links the old token to the new one with
`ReplacedByToken`, so one login gives a chain: `A -> B -> C`. When `A` is presented again,
the code follows the chain forward (`A.ReplacedByToken = B`, `B.ReplacedByToken = C`, ...)
and revokes every token that is still active. Another login (another device) is a different
chain and is not touched.

## Endpoints

| Method | Route | Body | Success | Errors |
|---|---|---|---|---|
| POST | `/api/auth/login` | `{ "email", "password" }` | 200 `{ access_token, refresh_token, expires_in }` | 400, 401 |
| POST | `/api/auth/refresh` | `{ "refresh_token" }` | 200 `{ access_token, refresh_token, expires_in }` | 400 missing, 401 invalid/expired/revoked/reused |
| POST | `/api/auth/logout` | `{ "refresh_token" }` | 204 | 400 missing |

Refresh and logout do not need an access token: the refresh token in the body is the proof.
After logout the access token still works until it expires (at most 15 minutes).

## Try it (PowerShell)

```powershell
$api = "http://localhost:5080/api/auth"

# 1. Login -> access + refresh token (token A)
$login = Invoke-RestMethod -Method Post "$api/login" -ContentType "application/json" `
  -Body (@{ email = "<your seed email>"; password = "<your seed password>" } | ConvertTo-Json)

# 2. Refresh with A -> new pair (token B). A is now revoked.
$second = Invoke-RestMethod -Method Post "$api/refresh" -ContentType "application/json" `
  -Body (@{ refresh_token = $login.refresh_token } | ConvertTo-Json)

# 3. Reuse A -> 401, B is revoked too, and the console shows the SECURITY warning
Invoke-RestMethod -Method Post "$api/refresh" -ContentType "application/json" `
  -Body (@{ refresh_token = $login.refresh_token } | ConvertTo-Json)

# 4. B no longer works either -> 401 (must log in again)
Invoke-RestMethod -Method Post "$api/refresh" -ContentType "application/json" `
  -Body (@{ refresh_token = $second.refresh_token } | ConvertTo-Json)

# 5. Logout (after a fresh login) -> 204
Invoke-RestMethod -Method Post "$api/logout" -ContentType "application/json" `
  -Body (@{ refresh_token = $login.refresh_token } | ConvertTo-Json)
```

## Tests

`QuotesApi.Tests/RefreshTokenTests.cs` covers: the hash is stored (not the token) with a 7-day expiry,
rotation and the `ReplacedByToken` link, a chain of refreshes, unknown/expired/missing tokens,
logout, reuse revoking the family plus the security log entry, and reuse not touching another login.

```powershell
dotnet test
```
