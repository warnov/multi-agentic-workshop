# Limpieza y redespliegue de Microsoft Foundry

Usa esta guía cuando necesites eliminar completamente los recursos de Azure creados por el setup de Foundry y desplegarlos nuevamente desde cero.

> [!WARNING]
> Estas operaciones eliminan permanentemente los recursos y datos de Foundry del workshop. Verifica la suscripción activa y los nombres de los recursos antes de continuar.

## Elimina el Resource Group completo, no recursos individuales

El despliegue crea sus recursos de Azure en `rg-contoso-retail` de forma predeterminada. Al eliminar este Resource Group se eliminan la Function App, Storage Account, App Service Plan, el proyecto de Foundry, el despliegue del modelo, las conexiones y las asignaciones de roles.

Los nombres de esos recursos terminan con un sufijo de 5 caracteres (`ais-contosoretail-<suffix>`). El script de setup lo genera al azar cuando crea el Resource Group y lo guarda en el tag `suffix` del grupo. Si ejecutas el script de nuevo sobre el mismo grupo, lo reutiliza; si eliminas el grupo y ejecutas el script otra vez, crea un grupo nuevo con un **sufijo nuevo**, así que todos los recursos reciben nombres nuevos.

Eso es lo que hace que el redespliegue funcione:

> [!IMPORTANT]
> Un recurso de Foundry creado de nuevo con el nombre de uno eliminado no puede alojar agentes hospedados. La versión de Julie aparece como `active`, pero al llamarla responde `404` (`Project not found` o `Subdomain does not map to a resource`). En nuestras pruebas, purgar el recurso eliminado y crearlo de nuevo con el mismo nombre no lo solucionó. Elimina siempre el **Resource Group completo** y deja que el script lo cree de nuevo; no elimines solo el recurso de Foundry.

## Requisitos previos

- Azure CLI instalado y actualizado.
- Una sesión activa en la suscripción de Azure correcta.
- Permisos para eliminar el Resource Group.
- Solo para la purga opcional: permisos para purgar recursos de Cognitive Services. Puede ser necesario tener el rol `Contributor` en el ámbito de la suscripción; el ámbito del Resource Group por sí solo no es suficiente para la operación de purga.

Confirma la suscripción activa:

```bash
az account show --output table
```

Si es necesario, selecciona la suscripción correcta:

```bash
az account set --subscription "<nombre-o-id-de-la-suscripcion>"
```

## Paso 1 - Elimina el Resource Group

```bash
az group delete \
  --name rg-contoso-retail \
  --yes
```

Espera a que termine la eliminación.

## Paso 2 - Despliega de nuevo

Desde la carpeta `op-flex`, ejecuta el script de despliegue como en la guía de setup (`pwsh ./deployFromAzure.ps1` en Codespaces o Cloud Shell, `pwsh ./deploy.ps1` en tu máquina). El script crea el Resource Group de nuevo con un sufijo nuevo.

## Paso 3 - Usa los nombres nuevos

Al terminar, el script muestra los valores nuevos (sufijo, URL de la Function App, endpoint del proyecto de Foundry, endpoint de búsqueda, cuenta de almacenamiento). Cópialos en el `appsettings.json` de `AndersDeployer` y `JulieDeployer`, porque los anteriores apuntan a recursos que ya no existen.

## Opcional - Purga el recurso de Foundry eliminado temporalmente

Azure conserva el recurso de Foundry eliminado en estado de eliminación temporal (soft-delete) hasta por 48 horas. No bloquea el nuevo despliegue, porque los recursos nuevos tienen nombres distintos. Purgarlo solo lo elimina de forma permanente.

Lista los recursos eliminados temporalmente (el recurso puede tardar algunos minutos en aparecer):

```bash
az cognitiveservices account list-deleted \
  --query "[].{Name:name, Location:location, ResourceGroup:resourceGroup}" \
  --output table
```

Púrgalo usando exactamente el nombre, el Resource Group original y la ubicación que aparecen en ese resultado:

```bash
az cognitiveservices account purge \
  --name ais-contosoretail-<suffix> \
  --resource-group rg-contoso-retail \
  --location eastus
```

El valor de `--resource-group` debe ser el nombre del Resource Group original, aunque ese grupo ya haya sido eliminado.

> [!CAUTION]
> La purga es permanente. Después de ejecutarla no se pueden recuperar el recurso, sus datos ni sus claves.

Verifica la purga:

```bash
az cognitiveservices account list-deleted \
  --query "[?name=='ais-contosoretail-<suffix>']" \
  --output table
```

Si no aparece ningún resultado, el recurso eliminado ya no está en la lista.

## Errores comunes

### No se encuentra el recurso eliminado

Es posible que la eliminación aún se esté propagando. Espera unos minutos, vuelve a ejecutar `az cognitiveservices account list-deleted` y usa exactamente el nombre, el Resource Group original y la ubicación que aparecen en el resultado.

### Error de autorización durante la purga

Verifica que tu cuenta tenga el permiso de purga requerido en el ámbito de la suscripción. El rol `Contributor` asignado únicamente al Resource Group eliminado no es suficiente.

### El despliegue indica que un nombre ya existe

Algunos de estos nombres (cuenta de almacenamiento, Function App) son únicos en todo Azure, así que otra persona puede tener ya ese nombre. Elimina el Resource Group y ejecuta el script de nuevo para obtener un sufijo distinto.