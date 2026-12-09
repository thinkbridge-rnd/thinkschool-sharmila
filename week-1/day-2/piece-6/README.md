```powershell
# 1. POST without a token -> 401
curl.exe -i -X POST http://localhost:5080/api/quotes -H "Content-Type: application/json" --data "@quote.json"

# 2. POST with a valid token -> 201 Created
curl.exe -i -X POST http://localhost:5080/api/quotes -H "Content-Type: application/json" -H "Authorization: Bearer <VALID_TOKEN>" --data "@quote.json"

# 3. POST with an expired token -> 401 + WWW-Authenticate: Bearer error="invalid_token", error_description="The token expired at '...'"
curl.exe -i -X POST http://localhost:5080/api/quotes -H "Content-Type: application/json" -H "Authorization: Bearer <EXPIRED_TOKEN>" --data "@quote.json"
```
