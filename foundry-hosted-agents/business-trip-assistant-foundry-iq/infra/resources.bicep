param location string
param deployerObjectId string

var suffix = uniqueString(subscription().id, resourceGroup().id)
var blobReader = subscriptionResourceId('Microsoft.Authorization/roleDefinitions', '2a2b9908-6ea1-4ae2-8e65-a410df84e7d1')
var blobContributor = subscriptionResourceId('Microsoft.Authorization/roleDefinitions', 'ba92f5b4-2d11-453d-a403-e96b0029c9fe')
var searchContributor = subscriptionResourceId('Microsoft.Authorization/roleDefinitions', '7ca78c08-252a-4471-8644-bb5ff32d4ba0')
var searchIndexContributor = subscriptionResourceId('Microsoft.Authorization/roleDefinitions', '8ebe5a00-799e-43f5-93ac-243d3dce84a7')
var searchIndexReader = subscriptionResourceId('Microsoft.Authorization/roleDefinitions', '1407120a-92aa-4202-b7e9-c0e197c71c8f')

resource storage 'Microsoft.Storage/storageAccounts@2023-05-01' = {
  name: 'sttrip${suffix}'
  location: location
  sku: { name: 'Standard_LRS' }
  kind: 'StorageV2'
  properties: {
    allowBlobPublicAccess: false
    allowSharedKeyAccess: false
    minimumTlsVersion: 'TLS1_2'
    supportsHttpsTrafficOnly: true
  }
}

resource blobService 'Microsoft.Storage/storageAccounts/blobServices@2023-05-01' = {
  parent: storage
  name: 'default'
}

resource container 'Microsoft.Storage/storageAccounts/blobServices/containers@2023-05-01' = {
  parent: blobService
  name: 'travel-policies'
  properties: { publicAccess: 'None' }
}

resource search 'Microsoft.Search/searchServices@2025-05-01' = {
  name: 'srch-trip-${suffix}'
  location: location
  sku: { name: 'basic' }
  identity: { type: 'SystemAssigned' }
  properties: {
    replicaCount: 1
    partitionCount: 1
    disableLocalAuth: true
    semanticSearch: 'free'
    publicNetworkAccess: 'enabled'
  }
}

resource searchReadsBlobs 'Microsoft.Authorization/roleAssignments@2022-04-01' = {
  name: guid(storage.id, search.id, blobReader)
  scope: storage
  properties: {
    roleDefinitionId: blobReader
    principalId: search.identity.principalId
    principalType: 'ServicePrincipal'
  }
}

resource deployerWritesBlobs 'Microsoft.Authorization/roleAssignments@2022-04-01' = {
  name: guid(storage.id, deployerObjectId, blobContributor)
  scope: storage
  properties: {
    roleDefinitionId: blobContributor
    principalId: deployerObjectId
    principalType: 'User'
  }
}

resource deployerManagesSearch 'Microsoft.Authorization/roleAssignments@2022-04-01' = {
  name: guid(search.id, deployerObjectId, searchContributor)
  scope: search
  properties: {
    roleDefinitionId: searchContributor
    principalId: deployerObjectId
    principalType: 'User'
  }
}

resource deployerWritesSearch 'Microsoft.Authorization/roleAssignments@2022-04-01' = {
  name: guid(search.id, deployerObjectId, searchIndexContributor)
  scope: search
  properties: {
    roleDefinitionId: searchIndexContributor
    principalId: deployerObjectId
    principalType: 'User'
  }
}

resource deployerReadsSearch 'Microsoft.Authorization/roleAssignments@2022-04-01' = {
  name: guid(search.id, deployerObjectId, searchIndexReader)
  scope: search
  properties: {
    roleDefinitionId: searchIndexReader
    principalId: deployerObjectId
    principalType: 'User'
  }
}

output storageResourceId string = storage.id
output storageAccountName string = storage.name
output searchResourceId string = search.id
output searchEndpoint string = 'https://${search.name}.search.windows.net'
output searchPrincipalId string = search.identity.principalId
