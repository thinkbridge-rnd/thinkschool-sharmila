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
  }
}

// azd reads these outputs: it pushes the image to this registry and prints the app URL.
output AZURE_RESOURCE_GROUP string = rg.name
output AZURE_CONTAINER_REGISTRY_ENDPOINT string = resources.outputs.registryLoginServer
output SERVICE_API_NAME string = resources.outputs.apiName
output SERVICE_API_URI string = resources.outputs.apiUri
