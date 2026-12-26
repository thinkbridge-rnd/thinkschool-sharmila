// Day 5 piece 4: entry point that azd runs for "azd provision" / "azd up".
// It creates one resource group for this azd environment and puts everything in it
// (see resources.bicep), so "azd down" can remove it all in one go.
targetScope = 'subscription'

@minLength(1)
@maxLength(64)
@description('Name of the azd environment (set by azd from AZURE_ENV_NAME).')
param environmentName string

@minLength(1)
@description('Azure region for all resources (set by azd from AZURE_LOCATION).')
param location string

// The two secrets come from the azd environment (azd env set ...), never from a file in git.
@secure()
@description('Password of the SQL Server admin login.')
param sqlAdminPassword string

@secure()
@description('Base64 text of at least 32 random bytes, used to sign the API\'s own JWTs.')
param jwtSigningKey string

// Optional: reuse an existing Container Apps environment (a free subscription allows only one).
@description('Name of an existing Container Apps environment. Empty = create a new one.')
param existingEnvironmentName string = ''

@description('Resource group of the existing Container Apps environment.')
param existingEnvironmentResourceGroup string = ''

// Day 5 piece 5: the EXISTING Application Insights resource from Day 4 piece 6 (appi-quotes-api).
// It is not created here: the app is linked to it, so the deployed API sends its telemetry
// to the same place the local API did. azd down does not delete it (it is in another resource group).
@minLength(1)
@description('Name of the existing Application Insights resource.')
param appInsightsName string

@minLength(1)
@description('Resource group of the existing Application Insights resource.')
param appInsightsResourceGroup string

// Day 5 piece 7: the user the smoke test logs in with. The deployed API has no sign-up endpoint,
// so DevUserSeeder creates this user at startup (only because SeedUser__Enabled is set to true).
// Both empty (the default) = no user is seeded, exactly like before this piece.
@description('Email of the smoke-test user. Empty = no user is seeded.')
param seedUserEmail string = ''

@secure()
@description('Password of the smoke-test user. Empty = no user is seeded.')
param seedUserPassword string = ''

// Week 3 day 5: the website, its proxy and the Managed Identity between the proxy and the API.
@minLength(36)
@maxLength(36)
@description('Client ID of the "QuotesAPI" app registration in the tenant of this subscription. Not a secret.')
param apiClientId string

@description('Custom domain of the website, without https://. Empty = only the default Azure address.')
param customDomain string = ''

// The database without a password (see resources.bicep).
param sqlEntraAdminObjectId string = ''
param sqlEntraAdminLogin string = ''

@allowed([
  'password'
  'managedIdentity'
])
param sqlAuth string = 'password'

resource appInsights 'Microsoft.Insights/components@2020-02-02' existing = {
  name: appInsightsName
  scope: resourceGroup(appInsightsResourceGroup)
}

// azd uses this tag to find the resources of the environment.
var tags = {
  'azd-env-name': environmentName
}

// Short unique suffix for resource names that must be unique in all of Azure
// (container registry, SQL server). The same inputs always give the same suffix.
var resourceToken = toLower(uniqueString(subscription().id, environmentName, location))

resource rg 'Microsoft.Resources/resourceGroups@2024-03-01' = {
  name: 'rg-${environmentName}'
  location: location
  tags: tags
}

module resources 'resources.bicep' = {
  name: 'resources'
  scope: rg
  params: {
    location: location
    tags: tags
    resourceToken: resourceToken
    sqlAdminPassword: sqlAdminPassword
    jwtSigningKey: jwtSigningKey
    existingEnvironmentName: existingEnvironmentName
    existingEnvironmentResourceGroup: existingEnvironmentResourceGroup
    // Read from the existing resource at deploy time; it is never written in a file.
    appInsightsConnectionString: appInsights.properties.ConnectionString
    seedUserEmail: seedUserEmail
    seedUserPassword: seedUserPassword
    apiClientId: apiClientId
    customDomain: customDomain
    sqlEntraAdminObjectId: sqlEntraAdminObjectId
    sqlEntraAdminLogin: sqlEntraAdminLogin
    sqlAuth: sqlAuth
  }
}

// Day 5 piece 5: the "EndpointLatency" KQL function, saved in the Log Analytics workspace
// that stores this App Insights data (see log-functions.bicep).
module logFunctions 'log-functions.bicep' = {
  name: 'log-functions'
  scope: resourceGroup(appInsightsResourceGroup)
  params: {
    // WorkspaceResourceId is the full id; the workspace name is its last part.
    workspaceName: last(split(appInsights.properties.WorkspaceResourceId, '/'))
  }
}

// azd reads these outputs: it pushes the image to this registry and prints the app URL.
output AZURE_RESOURCE_GROUP string = rg.name
output AZURE_CONTAINER_REGISTRY_ENDPOINT string = resources.outputs.registryLoginServer
output SERVICE_API_NAME string = resources.outputs.apiName
output SERVICE_API_URI string = resources.outputs.apiUri
output SERVICE_PROXY_NAME string = resources.outputs.proxyName
output SERVICE_PROXY_URI string = resources.outputs.proxyUri
// Week 3 day 5: needed once in .github/workflows/deploy-web.yml. None of these is a secret.
output WEBSITE_URI string = resources.outputs.websiteUri
output STATIC_WEB_APP_NAME string = resources.outputs.websiteName
output GITHUB_DEPLOY_CLIENT_ID string = resources.outputs.githubDeployClientId
output API_IDENTITY_NAME string = resources.outputs.apiIdentityName
