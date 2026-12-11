// Day 5 piece 5: saves the endpoint latency query as a KQL function in the Log Analytics workspace
// that holds the App Insights data (log-quotes-api, made on Day 4 piece 6).
// It is deployed into the workspace's own resource group (see the module in main.bicep).
//
// After "azd provision", open the workspace > Logs and run:
//   EndpointLatency            -> last 30 minutes
//   EndpointLatency(2h)        -> last 2 hours
//
// Why AppRequests and not requests: App Insights stores its data in this workspace.
// In App Insights > Logs the table is called "requests" (columns name, duration, timestamp);
// in the workspace the SAME data is in "AppRequests" (columns Name, DurationMs, TimeGenerated).
// A workspace function must use the workspace names. Durations are in milliseconds in both.

param workspaceName string

resource workspace 'Microsoft.OperationalInsights/workspaces@2023-09-01' existing = {
  name: workspaceName
}

resource endpointLatency 'Microsoft.OperationalInsights/workspaces/savedSearches@2020-08-01' = {
  parent: workspace
  name: 'quotes-endpoint-latency'
  properties: {
    category: 'Quotes API'
    displayName: 'Endpoint latency: count, p50 and p99 per endpoint'
    // The name used to call the function in a query.
    functionAlias: 'EndpointLatency'
    // Optional parameter with a default, so plain "EndpointLatency" means the last 30 minutes.
    functionParameters: 'lookback:timespan = 30m'
    query: '''
AppRequests
| where TimeGenerated > ago(lookback)
| summarize count(), p50 = percentile(DurationMs, 50), p99 = percentile(DurationMs, 99) by Name
| order by p99 desc
'''
    version: 2
  }
}
