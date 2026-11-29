# Microsoft Foundry cleanup and redeployment

Use this guide when you need to completely remove the Azure resources created by the Foundry setup and deploy them again from scratch.

> [!WARNING]
> These operations permanently delete the workshop's Foundry resources and data. Verify the active subscription and resource names before continuing.

## Delete the whole Resource Group, not individual resources

The deployment creates its Azure resources in `rg-contoso-retail` by default. Deleting this Resource Group removes the Function App, Storage Account, App Service Plan, Foundry project, model deployment, connections, and role assignments.

The names of those resources end with a 5-character suffix (`ais-contosoretail-<suffix>`). The setup script generates it at random when it creates the Resource Group and stores it in the group's `suffix` tag. Running the script again on the same group reuses it; deleting the group and running the script again creates a new group with a **new suffix**, so every resource gets a new name.

That is what makes the redeployment work:

> [!IMPORTANT]
> A Foundry resource created again with the name of a deleted one cannot host hosted agents. Julie's version shows `active`, but calling her answers `404` (`Project not found` or `Subdomain does not map to a resource`). In our tests, purging the deleted resource and creating it again with the same name did not fix it. Always delete the **whole Resource Group** and let the script create it again; do not delete only the Foundry resource.

## Prerequisites

- Azure CLI installed and updated.
- An active session in the correct Azure subscription.
- Permission to delete the Resource Group.
- Only for the optional purge: permission to purge Cognitive Services resources. A `Contributor` assignment may need to exist at subscription scope; Resource Group scope alone is not sufficient for the purge operation.

Confirm the active subscription:

```bash
az account show --output table
```

If necessary, select the correct subscription:

```bash
az account set --subscription "<subscription-name-or-id>"
```

## Step 1 - Delete the Resource Group

```bash
az group delete \
  --name rg-contoso-retail \
  --yes
```

Wait for the deletion to finish.

## Step 2 - Deploy again

From the `op-flex` folder, run the deployment script as in the setup guide (`pwsh ./deployFromAzure.ps1` in Codespaces or Cloud Shell, `pwsh ./deploy.ps1` on your machine). It creates the Resource Group again with a new suffix.

## Step 3 - Use the new names

The script prints the new values when it finishes (suffix, Function App URL, Foundry project endpoint, search endpoint, storage account). Copy them into the `appsettings.json` of `AndersDeployer` and `JulieDeployer`, because the old ones point to resources that no longer exist.

## Optional - Purge the soft-deleted Foundry resource

Azure keeps the deleted Foundry resource in a soft-deleted state for up to 48 hours. It does not block the new deployment, because the new resources have different names. Purging only removes it permanently.

List the soft-deleted resources (it may take a few minutes for the resource to appear):

```bash
az cognitiveservices account list-deleted \
  --query "[].{Name:name, Location:location, ResourceGroup:resourceGroup}" \
  --output table
```

Purge it using the exact name, original Resource Group and location from that output:

```bash
az cognitiveservices account purge \
  --name ais-contosoretail-<suffix> \
  --resource-group rg-contoso-retail \
  --location eastus
```

The `--resource-group` value must be the original Resource Group name, even though that group has already been deleted.

> [!CAUTION]
> Purging is permanent. The resource, its data, and its keys cannot be recovered afterward.

Verify the purge:

```bash
az cognitiveservices account list-deleted \
  --query "[?name=='ais-contosoretail-<suffix>']" \
  --output table
```

No result means the deleted resource is no longer listed.

## Common errors

### The deleted resource is not found

Deletion may still be propagating. Wait a few minutes, run `az cognitiveservices account list-deleted` again, and use the exact name, original Resource Group, and location shown in its output.

### Authorization failed during purge

Verify that your account has the required purge permission at subscription scope. A `Contributor` role assigned only on the deleted Resource Group is not sufficient.

### The deployment reports that a name already exists

Some of these names (storage account, Function App) are unique across Azure, so a name can already be taken by someone else. Delete the Resource Group and run the script again to get a different suffix.