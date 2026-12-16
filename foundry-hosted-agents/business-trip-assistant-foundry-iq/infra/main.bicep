targetScope = 'subscription'

@description('Name of a new, dedicated resource group for this sample.')
param resourceGroupName string
@description('Azure region supporting agentic retrieval.')
param location string
@description('Object ID of the user who prepares the sample.')
param deployerObjectId string

resource sampleGroup 'Microsoft.Resources/resourceGroups@2024-03-01' = {
  name: resourceGroupName
  location: location
  tags: { purpose: 'business-trip-foundry-iq-sample' }
}

module resources './resources.bicep' = {
  name: 'sample-resources'
  scope: sampleGroup
  params: {
    location: location
    deployerObjectId: deployerObjectId
  }
}

output storageResourceId string = resources.outputs.storageResourceId
output storageAccountName string = resources.outputs.storageAccountName
output searchResourceId string = resources.outputs.searchResourceId
output searchEndpoint string = resources.outputs.searchEndpoint
output searchPrincipalId string = resources.outputs.searchPrincipalId
