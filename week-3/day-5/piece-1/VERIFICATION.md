# Week 3 Day 5 Piece 1 - Deploy to Azure Static Web Apps

Live site: https://ambitious-mushroom-01e0b2e00.8.azurestaticapps.net

Custom domain: https://quotes-sharmila.duckdns.org (a free DuckDNS address, because I only use free services)

1. My brief to the agent

Deploy my Angular 21 app (`quotes-web`) to Azure Static Web Apps. It must show data from my real API, not mock data.

- Target URL: the default Azure address first, then a custom domain.
- API: `https://ca-quotes-cbqpdjthkb5ga.ambitioussea-756ec566.centralindia.azurecontainerapps.io`
- `GET /api/quotes?page=&size=` returns `items` (`id`, `author`, `text`, `createdAt`, `savedInCollections`), `page`, `size`, `totalCount`.
- `GET /api/quotes/{id}` returns `id`, `author`, `text`, `createdAt`, `collections`.
- `POST /api/auth/login` takes `email`, `password` and returns `access_token`.
- `POST /api/quotes` takes `author`, `text`. It needs the user's token.
- Auth: Managed Identity, no client secret. The API must answer 401 without a valid token.
- GitHub must sign in to Azure without a stored secret.
- Lighthouse 95 or more.

2. The agent's output

A browser cannot have a Managed Identity, so the agent added a small proxy that runs in Azure:

`browser -> QuotesProxy (Managed Identity) -> QuotesAPI -> Azure SQL`

| Part | File |
|---|---|
| SWA config | `quotes-web/public/staticwebapp.config.json` |
| Azure resources | `quotes-api/infra/resources.bicep` |
| CI/CD | `.github/workflows/deploy-web.yml` |
| Gets the token | `quotes-api/QuotesProxy/Program.cs`, `ApiForwarder.cs` |
| Checks the token | `quotes-api/QuotesApi/Auth/ProxyTokenMiddleware.cs`, `Extensions/AuthExtensions.cs` |

SWA config - a refresh on `/quotes/1` opens the app and not a 404 page:

```json
{
  "navigationFallback": {
    "rewrite": "/index.html",
    "exclude": ["/*.{js,css,ico,txt,map,json}", "/.well-known/*"]
  },
  "routes": [
    {
      "route": "/*.{js,css}",
      "headers": { "Cache-Control": "public, max-age=31536000, immutable" }
    }
  ],
  "globalHeaders": {
    "X-Content-Type-Options": "nosniff",
    "X-Frame-Options": "DENY",
    "Referrer-Policy": "strict-origin-when-cross-origin"
  }
}
```

CI/CD - after `npm ci`, the tests and the build. The IDs in the file are not secrets, and the token is read during the run:

```yaml
permissions:
  contents: read
  id-token: write # lets GitHub sign in to Azure with OIDC

steps:
  - run: npx ng test --watch=false
  - run: npx ng build
  - uses: azure/login@v2
    with:
      client-id: ${{ env.AZURE_CLIENT_ID }}
      tenant-id: ${{ env.AZURE_TENANT_ID }}
      subscription-id: ${{ env.AZURE_SUBSCRIPTION_ID }}
  - id: swa
    run: |
      token=$(az staticwebapp secrets list \
        --name "$STATIC_WEB_APP_NAME" --resource-group "$RESOURCE_GROUP" \
        --query "properties.apiKey" --output tsv)
      echo "::add-mask::$token"
      echo "token=$token" >> "$GITHUB_OUTPUT"
  - uses: Azure/static-web-apps-deploy@v1
    with:
      action: upload
      azure_static_web_apps_api_token: ${{ steps.swa.outputs.token }}
      app_location: quotes-web/dist/quotes-web/browser
      skip_app_build: true
```

Auth wiring - the proxy uses the Managed Identity only. There is no fallback to a secret:

```csharp
builder.Services.AddSingleton<TokenCredential>(services =>
    new ManagedIdentityCredential(ManagedIdentityId.FromUserAssignedClientId(
        services.GetRequiredService<IOptions<ProxyOptions>>().Value.ManagedIdentityClientId)));
```

It sends the token to my API in its own header, because `Authorization` holds the signed-in user's token:

```csharp
token = await _credential.GetTokenAsync(new TokenRequestContext([_options.ApiScope]), ct);
request.Headers.TryAddWithoutValidation("X-Proxy-Token", token.Token);
```

My API checks the signature, tenant, audience and lifetime of the token, and that it belongs to my proxy. No valid token gives 401. A valid token of another app gives 403.

3. Verification - on my real API

- Live URL: the quote list and `/quotes/1` load my real quotes. F5 on `/quotes/1` opens the same quote.
- Custom domain: `https://quotes-sharmila.duckdns.org/quotes` opens with HTTPS and shows the same quotes. I had to allow the new address in the proxy (CORS), otherwise the page would open without quotes.
- Direct call to `ca-quotes-.../api/quotes`: 401 "Proxy token required".
- Direct call with a forged token: 401.
- The same call through `ca-proxy-.../api/quotes`: 200 with my quotes. The API accepts only the proxy's Managed Identity token, so this proves that the token was sent.
- `smoke-test.ps1` on the live API: 41 passed, 0 failed, 1 skipped ("delete someone else's quote", because the live API has only one user. The automated tests check it).
- Sign-in limit: after 10 tries in one minute, the proxy answers 429 and the page says "Too many attempts".
- Sign out: the website calls `/api/auth/logout` and gets 204, so the refresh token is cancelled.
- Delete: I deleted a quote on the live site, and it disappeared from the list.
- GitHub Actions: "Deploy web" and "CI" are green.

Lighthouse on `/quotes`, run on Google's servers (PageSpeed Insights):

| | Performance | Accessibility | Best Practices | SEO |
|---|---|---|---|---|
| Desktop, Azure address | 100 | 100 | 100 | 100 |
| Mobile, Azure address | 98 | 100 | 100 | 100 |
| Desktop, custom domain | 100 | 100 | 100 | 100 |
| Mobile, custom domain | 98 | 100 | 100 | 100 |

Reports:

- Azure address: https://pagespeed.web.dev/analysis/https-ambitious-mushroom-01e0b2e00-8-azurestaticapps-net-quotes/x83i8xvxrkigv1oyy9uhtb
- Custom domain, mobile: https://pagespeed.web.dev/analysis/https-quotes-sharmila-duckdns-org-quotes/al3oslvfnh05hjzht2ylrf?form_factor=mobile
- Custom domain, desktop: https://pagespeed.web.dev/analysis/https-quotes-sharmila-duckdns-org-quotes/ngr3unqkso8boydhkarev3?form_factor=desktop

On my own computer the performance score was lower, because other programs were running.

States I tested:

- Loading: "Loading quotes..." while the API wakes up.
- Empty: `/quotes?page=99` shows "There are no quotes on this page."
- Error: I blocked the proxy in Chrome. The page tried 4 times, then showed "Cannot reach the Quotes API" with a "Try again" button. After I unblocked it and refreshed, my quotes came back.
- Failed token: 401, see above.

Secrets:

- The call from the website to my API uses no client secret. There is none in the repo, in GitHub or in the app settings of the website and the proxy.
- GitHub signs in to Azure with OIDC. The deployment token is read during the run and is not stored.
- My API signs in to the database with a Managed Identity, not a password. The SQL server still has an admin password, but my API does not use it.
- The key for signing login tokens is a secret of the Container App, not in the repo.

4. What was wrong and got fixed

- GitHub could not sign in to Azure (main example). The agent told Azure to trust `repo:thinkbridge-rnd/thinkschool-sharmila`, but GitHub sends the names with ID numbers: `repo:thinkbridge-rnd@161419152/thinkschool-sharmila@1488446053`. Azure answered `AADSTS700213`. The agent corrected it in `resources.bicep`.
- Wrong tenant. The agent first wanted to use the Entra IDs in `appsettings.json`. They belong to my other Azure account. A Managed Identity gets its token from its own tenant, so my API would have refused it. I registered the API in the correct account.
- The smoke test deleted one of my real quotes. It expected 403 for "someone else's quote", but the test user owned that quote. I checked `OwnerId` in the database, restored the quote, and the script no longer picks a quote by itself.
- Desktop Lighthouse was 82, because the page jumped when the quotes loaded. Now it is 100.
- The live site showed no quotes after a deploy. `azd up` changed the settings, but my API was not uploaded. When I tried again, my internet could not find `mcr.microsoft.com`. I ran `azd deploy api` on another connection, and it worked.

5. What breaks if my API changes

- `createdAt` is renamed: the quote list and the details page fail, because they format this date.
- `items` is renamed: the list cannot load.
- The API's client ID or tenant changes: the proxy's token is refused with 401, and the website shows an error instead of quotes.
- The proxy's Managed Identity is deleted: the proxy gets no token and answers 502.
- `POST /api/auth/login` changes: nobody can sign in or create quotes, but reading still works.
