#!/usr/bin/env bash
# Creates the demo's website on Azure. Run once, after "az login". Needs two environment variables:
#   APP_CONNECTION  the limited database login, never the owner
#   GEMINI_KEY      from Google AI Studio
# Usage: tools/azure-setup.sh <region> <github owner/repository>
set -euo pipefail
export MSYS_NO_PATHCONV=1 # Git Bash would rewrite the ids that start with /
region=$1 repository=$2 group=mowared app=mowared
: "${APP_CONNECTION:?}" "${GEMINI_KEY:?}"

for provider in Microsoft.App Microsoft.ManagedIdentity; do az provider register --namespace $provider --wait; done
az group create --name $group --location "$region" --output none
az containerapp env create --name $app --resource-group $group --location "$region" --logs-destination none --output none

# Starts with a sample image. The first release replaces it. One copy at most, and none when nobody visits.
az containerapp create --name $app --resource-group $group --environment $app --output none \
  --image mcr.microsoft.com/k8se/quickstart:latest --ingress external --target-port 8080 \
  --cpu 0.5 --memory 1Gi --min-replicas 0 --max-replicas 1 \
  --secrets "app-connection=$APP_CONNECTION" "gemini-key=$GEMINI_KEY" \
  --env-vars ASPNETCORE_FORWARDEDHEADERS_ENABLED=true PublicDemo=true DemoPassword=demo-password-123 SignIn__AttemptsPerMinute=60 \
    ConnectionStrings__App=secretref:app-connection Gemini__ApiKey=secretref:gemini-key

# GitHub may change this one app and nothing else, and only from the main branch.
az identity create --name $app-github --resource-group $group --location "$region" --output none
az identity federated-credential create --name main --identity-name $app-github --resource-group $group --output none \
  --issuer https://token.actions.githubusercontent.com --subject "repo:$repository:ref:refs/heads/main" --audiences api://AzureADTokenExchange
az role assignment create --role "Container Apps Contributor" --output none \
  --assignee-object-id "$(az identity show --name $app-github --resource-group $group --query principalId -o tsv)" --assignee-principal-type ServicePrincipal \
  --scope "$(az containerapp show --name $app --resource-group $group --query id -o tsv)"

echo "AZURE_CLIENT_ID=$(az identity show --name $app-github --resource-group $group --query clientId -o tsv)"
echo "AZURE_TENANT_ID=$(az account show --query tenantId -o tsv)"
echo "AZURE_SUBSCRIPTION_ID=$(az account show --query id -o tsv)"
echo "AZURE_APP=$app"
echo "AZURE_GROUP=$group"
echo "DEMO_URL=https://$(az containerapp show --name $app --resource-group $group --query properties.configuration.ingress.fqdn -o tsv)"
