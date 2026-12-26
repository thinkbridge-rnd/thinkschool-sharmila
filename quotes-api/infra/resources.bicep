// Day 5 piece 4: every Azure resource the Quotes API needs, all in one resource group.
//
//   Log Analytics workspace     <- container logs (the Serilog console output)
//   Container Registry (ACR)    <- azd pushes the API image here
//   Managed identity            <- lets the Container App pull from ACR without a password
//   SQL Server + database       <- the app's database (EF Core migrations run at startup)
//   Container Apps environment  <- the shared "cluster" the app runs in
//   Container App               <- the API itself, with a public https URL
//
// Day 5 piece 5: the app also gets the connection string of the EXISTING App Insights resource
// (appi-quotes-api, made on Day 4) as the APPLICATIONINSIGHTS_CONNECTION_STRING environment variable,
// so its OpenTelemetry traces, logs and metrics land in Azure.

// Week 3 day 5: the website and the way it reaches the API without a client secret.
//   browser -> Static Web App (the Angular files) ... the page then calls:
//   browser -> proxy (Container App with a Managed Identity) -> API
//
//   Static Web App              <- serves quotes-web, free plan
//   Proxy identity              <- the Managed Identity whose token the API accepts
//   Proxy Container App         <- QuotesProxy
//   GitHub deploy identity      <- lets GitHub Actions deploy the website without a stored secret

param location string
param tags object
param resourceToken string

@description('SQL Server admin login name (not a secret).')
param sqlAdminLogin string = 'quotesadmin'

@secure()
param sqlAdminPassword string

@secure()
param jwtSigningKey string

@description('Use the Azure SQL Database free offer (one free database per subscription).')
param useSqlFreeOffer bool = true

// A free subscription can have only ONE Container Apps environment in total.
// When these two are set, the app joins that existing environment instead of creating a new one.
// The app must be in the same region as the environment, so AZURE_LOCATION must be that region.
@description('Name of an existing Container Apps environment to reuse. Empty = create a new one.')
param existingEnvironmentName string = ''

@description('Resource group of the existing Container Apps environment.')
param existingEnvironmentResourceGroup string = ''

// Secure: the connection string contains the instrumentation key, so it is treated like a secret
// (not shown in the deployment history in the portal).
@secure()
@description('Connection string of the Application Insights resource the app sends telemetry to.')
param appInsightsConnectionString string

// Day 5 piece 7: the smoke-test user (see main.bicep). Both must be set, or nothing is seeded.
param seedUserEmail string = ''

@secure()
param seedUserPassword string = ''

// Week 3 day 5.
@description('Client ID of the app registration that stands for the Quotes API in Entra ID.')
param apiClientId string

@description('Custom domain of the website, without https://. Empty = none yet.')
param customDomain string = ''

@description('Region of the Static Web App. It is not offered in Central India; its files are served worldwide anyway.')
param websiteLocation string = 'eastasia'

// GitHub puts the numeric ids of the owner and the repository in the token (owner@id/name@id).
// The plain names are not enough: Azure compares the whole text and refuses the sign-in.
// The exact text is in the log of the "Sign in to Azure with OIDC" step ("subject claim").
@description('The GitHub repository that may deploy the website, as owner@id/name@id.')
param githubRepository string = 'thinkbridge-rnd@161419152/thinkschool-sharmila@1488446053'

@description('Only workflow runs on these branches can sign in to Azure.')
param githubBranches array = [
  'main'
  'week-3-day-5-piece-1'
]

// The database without a password: the API signs in to Azure SQL with its Managed Identity.
@description('Object ID of the Microsoft Entra user who is admin of the SQL server. Empty = no Entra admin.')
param sqlEntraAdminObjectId string = ''

@description('Name of that user, only shown in the portal.')
param sqlEntraAdminLogin string = ''

// Stay on "password" until infra/sql-managed-identity.sql has been run: before that, the
// identity has no access to the database and the API would not start.
@description('How the API signs in to the database.')
@allowed([
  'password'
  'managedIdentity'
])
param sqlAuth string = 'password'

var useSqlManagedIdentity = sqlAuth == 'managedIdentity'

var useExistingEnvironment = !empty(existingEnvironmentName)

// A Container App secret cannot have an empty value, so the seed secret and its three
// environment variables are only added when both values are set.
var seedUser = !empty(seedUserEmail) && !empty(seedUserPassword)

var seedUserSecrets = seedUser ? [
  {
    name: 'seed-user-password'
    value: seedUserPassword
  }
] : []

var seedUserEnv = seedUser ? [
  // "__" stands for ":" -> SeedUser:Email, SeedUser:Password, SeedUser:Enabled.
  {
    name: 'SeedUser__Email'
    value: seedUserEmail
  }
  {
    name: 'SeedUser__Password'
    secretRef: 'seed-user-password'
  }
  // Outside Development the seeder does nothing unless this is true.
  {
    name: 'SeedUser__Enabled'
    value: 'true'
  }
] : []

// ---------- Logs ----------
// Only needed for a new environment; an existing environment already has its own logs.
resource logs 'Microsoft.OperationalInsights/workspaces@2023-09-01' = if (!useExistingEnvironment) {
  name: 'log-${resourceToken}'
  location: location
  tags: tags
  properties: {
    sku: {
      name: 'PerGB2018'
    }
    retentionInDays: 30
  }
}

// ---------- Container Registry ----------
// Registry names allow only letters and digits, no "-".
resource registry 'Microsoft.ContainerRegistry/registries@2023-07-01' = {
  name: 'cr${resourceToken}'
  location: location
  tags: tags
  sku: {
    name: 'Basic'
  }
  properties: {
    // No admin user name/password: the app pulls with its managed identity instead.
    adminUserEnabled: false
  }
}

// ---------- Identity used by the app to pull its image ----------
resource identity 'Microsoft.ManagedIdentity/userAssignedIdentities@2023-01-31' = {
  name: 'id-${resourceToken}'
  location: location
  tags: tags
}

// Built-in role "AcrPull" = can download images from the registry, nothing more.
var acrPullRoleId = '7f951dda-4ed3-4680-a7ca-43fe172d538d'

resource acrPull 'Microsoft.Authorization/roleAssignments@2022-04-01' = {
  name: guid(registry.id, identity.id, acrPullRoleId)
  scope: registry
  properties: {
    roleDefinitionId: subscriptionResourceId('Microsoft.Authorization/roleDefinitions', acrPullRoleId)
    principalId: identity.properties.principalId
    principalType: 'ServicePrincipal'
  }
}

// ---------- SQL Server + database ----------
resource sqlServer 'Microsoft.Sql/servers@2023-08-01-preview' = {
  name: 'sql-${resourceToken}'
  location: location
  tags: tags
  properties: {
    administratorLogin: sqlAdminLogin
    administratorLoginPassword: sqlAdminPassword
    minimalTlsVersion: '1.2'
    publicNetworkAccess: 'Enabled'
  }
}

// Only an Entra admin can give a Managed Identity access to a database.
resource sqlEntraAdmin 'Microsoft.Sql/servers/administrators@2023-08-01-preview' = if (!empty(sqlEntraAdminObjectId)) {
  parent: sqlServer
  name: 'ActiveDirectory'
  properties: {
    administratorType: 'ActiveDirectory'
    login: sqlEntraAdminLogin
    sid: sqlEntraAdminObjectId
    tenantId: subscription().tenantId
  }
}

// The special 0.0.0.0 - 0.0.0.0 rule means "allow connections from Azure services",
// which includes the Container App. Your own PC is NOT allowed by this rule.
resource allowAzureServices 'Microsoft.Sql/servers/firewallRules@2023-08-01-preview' = {
  parent: sqlServer
  name: 'AllowAllWindowsAzureIps'
  properties: {
    startIpAddress: '0.0.0.0'
    endIpAddress: '0.0.0.0'
  }
}

// Serverless database: it pauses when idle, so the first request after a pause is slow
// (about a minute) while it wakes up. With the free offer it pauses instead of charging
// money when the monthly free amount is used up.
resource sqlDatabase 'Microsoft.Sql/servers/databases@2023-08-01-preview' = {
  parent: sqlServer
  name: 'quotes'
  location: location
  tags: tags
  sku: {
    name: 'GP_S_Gen5_2'
    tier: 'GeneralPurpose'
  }
  properties: {
    useFreeLimit: useSqlFreeOffer
    freeLimitExhaustionBehavior: useSqlFreeOffer ? 'AutoPause' : null
    autoPauseDelay: 60
    minCapacity: json('0.5')
    maxSizeBytes: 34359738368 // 32 GB, the free offer limit
  }
}

// Connect Timeout=60: a paused serverless database needs time to wake up. With the default
// 15 seconds, the migrations at startup could time out and the container would restart.
var sqlConnectionString = 'Server=tcp:${sqlServer.properties.fullyQualifiedDomainName},1433;Database=${sqlDatabase.name};User ID=${sqlAdminLogin};Password=${sqlAdminPassword};Encrypt=True;TrustServerCertificate=False;Connect Timeout=60;'

// The same database without a password. "User Id" is the client ID of the API's Managed Identity;
// the SQL client asks Azure for a token by itself. Nothing in this text is a secret.
var sqlManagedIdentityConnectionString = 'Server=tcp:${sqlServer.properties.fullyQualifiedDomainName},1433;Database=${sqlDatabase.name};Authentication=Active Directory Managed Identity;User Id=${identity.properties.clientId};Encrypt=True;TrustServerCertificate=False;Connect Timeout=60;'

var sqlSecrets = useSqlManagedIdentity ? [] : [
  {
    name: 'sql-connection-string'
    value: sqlConnectionString
  }
]

// "__" stands for ":" -> ConnectionStrings:Quotes, the same name run-container.ps1 uses locally.
var sqlEnv = useSqlManagedIdentity ? [
  {
    name: 'ConnectionStrings__Quotes'
    value: sqlManagedIdentityConnectionString
  }
] : [
  {
    name: 'ConnectionStrings__Quotes'
    secretRef: 'sql-connection-string'
  }
]

// ---------- Container Apps environment ----------
resource containerAppsEnvironment 'Microsoft.App/managedEnvironments@2024-03-01' = if (!useExistingEnvironment) {
  name: 'cae-${resourceToken}'
  location: location
  tags: tags
  properties: {
    appLogsConfiguration: {
      destination: 'log-analytics'
      logAnalyticsConfiguration: {
        customerId: logs!.properties.customerId
        sharedKey: logs!.listKeys().primarySharedKey
      }
    }
  }
}

// The id of the environment the app runs in: the existing one, or the new one above.
var environmentId = useExistingEnvironment
  ? resourceId(existingEnvironmentResourceGroup, 'Microsoft.App/managedEnvironments', existingEnvironmentName)
  : containerAppsEnvironment!.id

// ---------- The API ----------
resource api 'Microsoft.App/containerApps@2024-03-01' = {
  name: 'ca-quotes-${resourceToken}'
  location: location
  // azd-service-name must match the service name in azure.yaml ("api").
  tags: union(tags, { 'azd-service-name': 'api' })
  identity: {
    type: 'UserAssigned'
    userAssignedIdentities: {
      '${identity.id}': {}
    }
  }
  properties: {
    managedEnvironmentId: environmentId
    configuration: {
      ingress: {
        external: true
        // The .NET base image makes the app listen on 8080 (ASPNETCORE_HTTP_PORTS=8080).
        targetPort: 8080
        transport: 'auto'
      }
      registries: [
        {
          server: registry.properties.loginServer
          identity: identity.id
        }
      ]
      // Secrets are stored in the Container App and handed to the container as
      // environment variables below. They are never in the image or in git.
      secrets: concat([
        {
          name: 'jwt-signing-key'
          value: jwtSigningKey
        }
        {
          name: 'appinsights-connection-string'
          value: appInsightsConnectionString
        }
      ], sqlSecrets, seedUserSecrets)
    }
    template: {
      containers: [
        {
          name: 'api'
          // Placeholder image for the very first "azd provision"; "azd deploy" replaces it
          // with the real QuotesApi image from the registry.
          image: 'mcr.microsoft.com/azuredocs/containerapps-helloworld:latest'
          resources: {
            cpu: json('0.5')
            memory: '1Gi'
          }
          env: concat([
            // "__" stands for ":" -> Jwt:SigningKey, the same name run-container.ps1 uses locally.
            {
              name: 'Jwt__SigningKey'
              secretRef: 'jwt-signing-key'
            }
            // The standard name. AzureMonitorSetup.GetConnectionString reads it, and then
            // Program.cs turns on UseAzureMonitor (traces, logs and metrics to App Insights).
            {
              name: 'APPLICATIONINSIGHTS_CONNECTION_STRING'
              secretRef: 'appinsights-connection-string'
            }
            // Week 3 day 5: answer only calls that carry the token of the proxy's Managed Identity.
            {
              name: 'ProxyAuth__Required'
              value: 'true'
            }
            {
              name: 'ProxyAuth__ClientId'
              value: proxyIdentity.properties.clientId
            }
            // A Managed Identity gets its tokens from the tenant of its own subscription,
            // so that is the tenant the API must trust.
            {
              name: 'Entra__TenantId'
              value: subscription().tenantId
            }
            {
              name: 'Entra__ClientId'
              value: apiClientId
            }
            {
              name: 'Entra__Audience'
              value: apiClientId
            }
          ], sqlEnv, seedUserEnv)
        }
      ]
      scale: {
        // 0 = no cost while nobody calls the API; the first request after idle is slower.
        minReplicas: 0
        maxReplicas: 1
      }
    }
  }
  dependsOn: [
    // The app can only pull its image after it has the AcrPull role.
    acrPull
    allowAzureServices
  ]
}

// ---------- Website (quotes-web) ----------
// Only the empty site is created here. GitHub Actions uploads the Angular files
// (.github/workflows/deploy-web.yml).
resource website 'Microsoft.Web/staticSites@2023-12-01' = {
  name: 'swa-quotes-${resourceToken}'
  location: websiteLocation
  tags: tags
  sku: {
    name: 'Free'
    tier: 'Free'
  }
  properties: {}
}

// ---------- Proxy ----------
// The Managed Identity of the proxy. It has no password: Azure gives a token to the app that
// runs as this identity, and to nobody else.
resource proxyIdentity 'Microsoft.ManagedIdentity/userAssignedIdentities@2023-01-31' = {
  name: 'id-proxy-${resourceToken}'
  location: location
  tags: tags
}

// The proxy's image is in the same registry, so its identity needs the AcrPull role too.
resource proxyAcrPull 'Microsoft.Authorization/roleAssignments@2022-04-01' = {
  name: guid(registry.id, proxyIdentity.id, acrPullRoleId)
  scope: registry
  properties: {
    roleDefinitionId: subscriptionResourceId('Microsoft.Authorization/roleDefinitions', acrPullRoleId)
    principalId: proxyIdentity.properties.principalId
    principalType: 'ServicePrincipal'
  }
}

var defaultWebsiteOrigin = 'https://${website.properties.defaultHostname}'

resource proxy 'Microsoft.App/containerApps@2024-03-01' = {
  name: 'ca-proxy-${resourceToken}'
  location: location
  // Must match the service name "proxy" in azure.yaml.
  tags: union(tags, { 'azd-service-name': 'proxy' })
  identity: {
    type: 'UserAssigned'
    userAssignedIdentities: {
      '${proxyIdentity.id}': {}
    }
  }
  properties: {
    managedEnvironmentId: environmentId
    configuration: {
      ingress: {
        external: true
        targetPort: 8080
        transport: 'auto'
      }
      registries: [
        {
          server: registry.properties.loginServer
          identity: proxyIdentity.id
        }
      ]
      // No "secrets" here on purpose: this app has none.
    }
    template: {
      containers: [
        {
          name: 'proxy'
          // Placeholder for the first "azd provision", like the API above.
          image: 'mcr.microsoft.com/azuredocs/containerapps-helloworld:latest'
          resources: {
            cpu: json('0.25')
            memory: '0.5Gi'
          }
          env: [
            {
              name: 'Proxy__ApiBaseUrl'
              value: 'https://${api.properties.configuration.ingress.fqdn}'
            }
            {
              name: 'Proxy__ApiClientId'
              value: apiClientId
            }
            {
              name: 'Proxy__ManagedIdentityClientId'
              value: proxyIdentity.properties.clientId
            }
            {
              name: 'Proxy__AllowedOrigins'
              value: empty(customDomain) ? defaultWebsiteOrigin : '${defaultWebsiteOrigin},https://${customDomain}'
            }
          ]
        }
      ]
      scale: {
        minReplicas: 0
        maxReplicas: 1
      }
    }
  }
  dependsOn: [
    proxyAcrPull
  ]
}

// ---------- GitHub Actions ----------
// OIDC: for each run, GitHub signs a short-lived token that says "I am this repository on this
// branch". Azure trusts exactly the subjects below, so no password is stored in GitHub.
resource githubIdentity 'Microsoft.ManagedIdentity/userAssignedIdentities@2023-01-31' = {
  name: 'id-github-${resourceToken}'
  location: location
  tags: tags
}

// Azure allows only one change at a time on an identity's credentials.
@batchSize(1)
resource githubCredentials 'Microsoft.ManagedIdentity/userAssignedIdentities/federatedIdentityCredentials@2023-01-31' = [
  for branch in githubBranches: {
    parent: githubIdentity
    name: 'github-${branch}'
    properties: {
      issuer: 'https://token.actions.githubusercontent.com'
      subject: 'repo:${githubRepository}:ref:refs/heads/${branch}'
      audiences: [
        'api://AzureADTokenExchange'
      ]
    }
  }
]

// Built-in role "Contributor", but only on the website: GitHub cannot touch the API or the database.
var contributorRoleId = 'b24988ac-6180-42a0-ab88-20f7382dd24c'

resource githubCanDeployWebsite 'Microsoft.Authorization/roleAssignments@2022-04-01' = {
  name: guid(website.id, githubIdentity.id, contributorRoleId)
  scope: website
  properties: {
    roleDefinitionId: subscriptionResourceId('Microsoft.Authorization/roleDefinitions', contributorRoleId)
    principalId: githubIdentity.properties.principalId
    principalType: 'ServicePrincipal'
  }
}

// The user name to use in infra/sql-managed-identity.sql.
output apiIdentityName string = identity.name
output registryLoginServer string = registry.properties.loginServer
output apiName string = api.name
output apiUri string = 'https://${api.properties.configuration.ingress.fqdn}'
output proxyName string = proxy.name
output proxyUri string = 'https://${proxy.properties.configuration.ingress.fqdn}'
output websiteName string = website.name
output websiteUri string = defaultWebsiteOrigin
output githubDeployClientId string = githubIdentity.properties.clientId
