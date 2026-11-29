# Microsoft Foundry — Intro y Setup de Infraestructura

## Introducción

Esta sección del taller cubre la **capa de razonamiento y ejecución** de la arquitectura multi-agéntica de Contoso Retail, implementada sobre **Microsoft Foundry**. Aquí se construyen los agentes inteligentes que interpretan datos y planifican acciones (ejecutando algunas), a partir de la información generada por la capa de datos (Microsoft Fabric).

### Agentes de esta capa

| Agente | Rol | Descripción |
|--------|-----|-------------|
| **Anders** | Executor Agent | Recibe solicitudes de acciones operativas (como la generación de reportes o renderizado de órdenes) y las ejecuta interactuando con servicios externos como la Azure Function `FxContosoRetail`. Tipo: `kind: "prompt"` con herramienta OpenAPI. |
| **Julie** | Planner Workflow | Orquesta campañas de marketing personalizadas. Recibe una descripción de segmento de clientes y ejecuta un workflow de dos pasos: (1) pide a **SqlAgent** los clientes del segmento (genera el T-SQL y lo ejecuta contra Fabric mediante la herramienta **Function App OpenAPI**), (2) pide a **MarketingAgent** (con Web Search y el catálogo de productos de Contoso en Foundry IQ) un mensaje por cliente que recomienda productos reales, y organiza el resultado como JSON de campaña de correos. Tipo: `kind: "hosted"`, construido con Microsoft Agent Framework. |

### Arquitectura general

La capa Foundry se ubica en el centro de la arquitectura de tres capas:

```
┌─────────────────────┐
│   Copilot Studio    │  ← Capa de interacción (Charles, Bill, Ric)
├─────────────────────┤
│  Microsoft Foundry  │  ← Capa de razonamiento (Anders, Julie) ★
├─────────────────────┤
│  Microsoft Fabric   │  ← Capa de datos (Mark, Amy)
└─────────────────────┘
```

Los agentes Anders y Julie utilizan modelos GPT-5.1 desplegados en Azure AI Services para razonar sobre la información del negocio. Anders consume directamente la API de `FxContosoRetail` vía herramienta OpenAPI. Julie es un agente hospedado cuyo código ejecuta un workflow multi-agente: pide a **SqlAgent** los clientes (genera el T-SQL y lo ejecuta contra Fabric mediante una herramienta OpenAPI de la Function App) y a **MarketingAgent** un mensaje personalizado por cliente (con Web Search y un catálogo de productos servido por Foundry IQ), y el orden de los pasos lo fija el workflow.

---

## Setup con GitHub Codespaces

> 💡 **¿Prefieres trabajar en tu máquina local?** Consulta [setup.md](setup.md) para instrucciones de instalación manual con Azure CLI, .NET y PowerShell 7.

GitHub Codespaces proporciona un entorno de desarrollo completo en la nube, pre-configurado con todas las herramientas necesarias. No necesitas instalar nada en tu máquina — solo necesitas un navegador y acceso al repositorio de GitHub.

> [!IMPORTANT]
> **Requisito: cuenta de GitHub**
> Para usar GitHub Codespaces necesitas una cuenta de GitHub. Si aún no tienes una, puedes crear una cuenta gratuita siguiendo las instrucciones en [https://docs.github.com/en/get-started/start-your-journey/creating-an-account-on-github](https://docs.github.com/en/get-started/start-your-journey/creating-an-account-on-github).

### ¿Qué incluye el entorno?

| Herramienta | Viene preinstalada |
|---|---|
| SDK de .NET 10 (LTS) | ✅ |
| Azure CLI (última versión) | ✅ |
| PowerShell 7+ | ✅ |
| C# Dev Kit (extensión VS Code) | ✅ |
| Bicep (extensión VS Code) | ✅ |
| REST Client (extensión VS Code) | ✅ |

---

### Paso 1: Acceder al repositorio en GitHub

1. Abre el navegador y navega a la URL del repositorio GitHub del taller que te indicó el instructor.
2. Inicia sesión en GitHub.
---

### Paso 2: Crear el Codespace

1. En la página principal del repositorio, haz clic en el botón verde **`< > Code`**.
2. Selecciona la pestaña **Codespaces**.
3. Haz clic en **"Create codespace on master"**.

   > 💡 Si ves la opción de elegir el tipo de máquina, la opción **2-core** es más que suficiente para este taller.

4. Espera entre **2 y 4 minutos** mientras GitHub construye el entorno. Verás una pantalla de carga con logs de construcción. **Esto solo ocurre la primera vez** — las sesiones posteriores inician en segundos porque el entorno queda guardado.

5. Cuando el entorno esté listo, se abrirá **VS Code en el navegador** con todos los archivos del repositorio ya disponibles en el panel izquierdo y las dependencias de .NET ya restauradas. Si la conexión a través del navegador se complica, se recomienda lanzar el codespace en Visual Studio local, indicando esto desde la sección de Code del repo en Github:  
   ![Instrucciones para abrir Codespace en VS Code local](../../../assets/codespaces-instructions.png)


> 💡 **¿Prefieres VS Code de escritorio?** Si tienes VS Code instalado en tu máquina con la extensión **GitHub Codespaces**, puedes hacer clic en el ícono `><` (esquina inferior izquierda) → *Connect to Codespace* para conectarte desde VS Code local sin perder el entorno de nube.

---

### Paso 3: Verificar que el entorno está listo

> **¿Reutilizas un Codespace?** Ejecuta **Codespaces: Rebuild Container** desde la paleta de comandos para cargar la imagen de .NET 10. En Azure Cloud Shell, comprueba primero el SDK instalado desde la carpeta de Foundry; si no está disponible .NET 10, usa Codespaces o el entorno local.

> [!NOTE]
> **Los comandos de esta guía están escritos para bash.** La terminal de Codespaces es un shell bash (Linux), así que puedes copiarlos y pegarlos tal cual. Los scripts de PowerShell (`.ps1`) se lanzan desde esa misma terminal bash con `pwsh`, por lo que nunca necesitas cambiar de shell. Si usas Azure Cloud Shell, selecciona el entorno **Bash**.

Abre la terminal integrada con <kbd>Ctrl</kbd>+<kbd>`</kbd> (o **Terminal → New Terminal**) y ejecuta los tres comandos siguientes para confirmar que todo está instalado:

```bash
cd es/labs/foundry
dotnet --version
```
Debes ver algo como `10.0.xxx`.

```bash
az version
```
Debes ver la versión de Azure CLI instalada (JSON con `"azure-cli": "2.x.x"`).

```bash
pwsh --version
```
Debes ver `PowerShell 7.x.x`.

Si los tres responden correctamente, restaura las dependencias .NET del taller:

```bash
dotnet restore code/taller-multi-agentic.sln
dotnet restore code/api/FxContosoRetail/FxContosoRetail.csproj
cd ../../..
```

El segundo comando restaura la Function App por separado: `Azure.Functions.Sdk` prepara las extensiones de Functions solo cuando se restaura ese proyecto directamente, no a través de la solución.

El entorno está listo para los siguientes pasos.

---

### Paso 4: Autenticarse en Azure



En la terminal del Codespace, ejecuta:

```bash
az login --use-device-code
```


Verás una salida similar a esta:

```
To sign in, use a web browser to open the page https://microsoft.com/devicelogin
and enter the code XXXXXXXX to authenticate.
```

Sigue estos pasos:
1. Abre `https://microsoft.com/devicelogin` en tu navegador (en una nueva pestaña).
2. Ingresa el código de 8 caracteres que aparece en la terminal del Codespace.
3. Selecciona la **cuenta de Azure del taller**.
4. Autoriza el acceso cuando se te solicite.
5. Vuelve a la terminal del Codespace — en unos segundos verás la lista de suscripciones disponibles.

Verifica que la suscripción activa sea la correcta:

```bash
az account show --output table
```

Si necesitas cambiarla:

```bash
az account set --subscription "nombre-o-id-de-la-suscripcion"
```

---

### Paso 6: Obtener los parámetros de Microsoft Fabric

Para el Lab 4 (Julie/SqlAgent), necesitarás dos valores del Warehouse de Fabric:

- **FabricWarehouseSqlEndpoint**: endpoint SQL del Warehouse, sin `tcp://` ni puerto. Ejemplo: `xyz.datawarehouse.fabric.microsoft.com`
- **FabricWarehouseDatabase**: nombre exacto y completo de la base de datos.

Para obtenerlos desde el portal de Fabric, sigue la guía [sql-parameters.md](./setup/sql-parameters.md).

> **Nota:** Si no tienes estos valores aún, puedes omitirlos. El despliegue continuará sin ellos y el resto de la infraestructura se creará correctamente. Podrás configurar la conexión SQL manualmente más adelante desde el portal de Azure.

---

### Paso 7: Ejecutar el script de despliegue

En la terminal del Codespace, navega a la carpeta del script:

```bash
cd /workspaces/multi-agentic-workshop/es/labs/foundry/setup/op-flex
```

Ejecuta el script de despliegue (usando `pwsh` para iniciar PowerShell 7):

```bash
pwsh ./deployFromAzure.ps1
```

El script solo te pedirá los parámetros opcionales. Presiona <kbd>Enter</kbd> para aceptar los valores por defecto de `Location` y `ResourceGroupName`:

```
Presiona Enter para default.
Location [eastus]:
ResourceGroupName [rg-contoso-retail]:
¿Deseas configurar ahora la conexión SQL de Fabric para Lab04? (s/N): s
FabricWarehouseSqlEndpoint (sin protocolo, sin puerto): kqbvkknqlijebcyrtw2rgtsx2e-dvthxhg2tsuurev2kck26gww4q.database.fabric.microsoft.com
FabricWarehouseDatabase: retail_sqldatabase_danrdol6ases3c-6d18d61e-43a5-4281-a754-b255fc9a6c9b
```

Verás la confirmación del plan antes de que comience la ejecución:

```
========================================
 Taller Multi-Agéntico - Despliegue
 Plan: Flex Consumption (FC1 / Linux)
 Modo: Azure Cloud Shell
========================================

  Suscripción:    Mi Suscripción Azure (xxxxxxxx-xxxx-xxxx-xxxx-xxxxxxxxxxxx)
  Sufijo:         ab3f2
  Location:       eastus
  Resource Group: rg-contoso-retail
  Fabric SQL:     kqbvkknqlijebcyrtw2rgtsx2e-...
  Fabric DB:      retail_sqldatabase_...
```

A continuación verás el progreso del despliegue recurso a recurso:

```
  ⏳ CognitiveServices/accounts/ais-contosoretail-ab3f2 ...
  ✅ Storage/storageAccounts/stcontosoretailab3f2
  ✅ Web/serverFarms/asp-contosoretail-ab3f2
  ✅ Web/sites/func-contosoretail-ab3f2
  ✅ CognitiveServices/accounts/ais-contosoretail-ab3f2
  ✅ Código publicado exitosamente.
```

El proceso completo toma entre **5 y 10 minutos**. Crear el servicio de búsqueda (Foundry IQ, usado por el Lab 4) es la parte más lenta y puede tardar unos minutos más.

> 💰 **Nivel del servicio de búsqueda.** El script crea un servicio de Foundry IQ (Azure AI Search) para el catálogo de productos del Lab 4. Por defecto usa el nivel `basic` (unos US$2.5 por día mientras exista). Para elegir otro, pasa `-SearchSku`: `./deployFromAzure.ps1 -SearchSku free`. El nivel `free` no cuesta nada pero permite solo **uno** por suscripción: si ya tienes uno, el despliegue falla con `ServiceQuotaExceeded`. Elimina el grupo de recursos al terminar el taller.

> 👁️ **¡Toma nota de la salida final!** Al terminar, el script muestra los nombres y URLs de todos los recursos creados. Necesitarás estos valores para configurar los agentes en los siguientes pasos.

---

### Paso 8: Registrar los outputs del despliegue

Al finalizar, anota estos valores de la salida del script:

| Output del script | Descripción | Dónde se usa |
|---|---|---|
| `Sufijo único` | 5 caracteres, ej: `ab3f2` | Para identificar tus recursos en Azure |
| `Storage Account` | Nombre de la cuenta de storage | `appsettings.json` de Julie (catálogo de productos) |
| `Function App Base URL` | URL base de la API | `appsettings.json` de Anders y Julie |
| `Foundry Project Endpoint` | Endpoint del proyecto Foundry | `appsettings.json` de Anders y Julie |
| `Subscription ID` | ID de la suscripción | `appsettings.json` de Julie (RBAC) |
| `Resource Group` | Nombre del grupo de recursos | `appsettings.json` de Julie (RBAC) |
| `Search Endpoint` | URL del servicio de búsqueda de Foundry IQ | `appsettings.json` de Julie (catálogo de productos) |

---

### Paso 9: Configurar los appsettings.json de los agentes

#### Anders (Lab 3)

En el panel de archivos del Codespace, abre:
`es/labs/foundry/code/agents/AndersDeployer/ms-foundry/appsettings.json`

Reemplaza los valores `<suffix>` con el sufijo que obtuviste en el paso anterior:

```json
{
  "FoundryProjectEndpoint": "https://ais-contosoretail-<suffix>.services.ai.azure.com/api/projects/aip-contosoretail-<suffix>",
  "ModelDeploymentName": "gpt-deployment",
  "FunctionAppBaseUrl": "https://func-contosoretail-<suffix>.azurewebsites.net/api",
  "TenantId": ""
}
```

> **TenantId**: déjalo vacío si solo tienes una cuenta de Azure activa en el Codespace (lo habitual). Si estás trabajando localmente y tienes múltiples tenants, ingresa el Tenant ID del tenant del taller:
> ```bash
> az account show --query tenantId -o tsv
> ```

#### Julie (Lab 4)

Abre `es/labs/foundry/code/agents/JulieDeployer/appsettings.json` y completa todos los valores usando los outputs del despliegue anotados en el Paso 8.

---

### Paso 10: Asignar permisos RBAC en Foundry

Para que los agentes puedan crearse y ejecutarse, tu usuario necesita el rol **Cognitive Services User** sobre el recurso de AI Services. Sin este rol obtendrás un error `PermissionDenied` al intentar crear agentes.

Ejecuta el script `assign-role.sh` desde la carpeta `setup`. Si vienes del Paso 7 (estás en `setup/op-flex`), basta con subir un nivel:

```bash
cd ..
bash assign-role.sh
```

Espera **1 minuto** para que se propague el permiso antes de ejecutar los agentes.

> **Nota:** Si obtienes un error `RoleAssignmentExists`, el rol ya fue asignado automáticamente por el script de despliegue. Puedes continuar.

> **Foundry IQ (Lab 4).** El mismo script también asigna *Search Service Contributor*, *Search Index Data Contributor* y *Storage Blob Data Contributor* sobre `rg-contoso-retail`. El deployer de Julie usa tu identidad para subir el catálogo de productos y crear la base de conocimiento de Foundry IQ, y ser Owner no incluye estos roles de datos.

> **Agentes hospedados (Lab 4).** Julie se despliega como agente hospedado y se ejecuta con su propia identidad de Microsoft Entra, que necesita el rol **Foundry User** sobre el proyecto. El deployer de Julie crea esa asignación por ti, así que tu propio usuario debe tener **Foundry Project Manager** en el ámbito del proyecto u **Owner** en `rg-contoso-retail`. Si no puede, el deployer imprime el comando `az role assignment create` exacto para que lo ejecute un administrador.

---

### Paso 11: Verificar el despliegue

Confirma que todos los recursos se crearon correctamente:

```bash
az resource list --resource-group rg-contoso-retail --output table
```

Debes ver **seis recursos**, todos con `Succeeded` en la columna **Status**. La salida se parece a esta (tu `{suffix}` será distinto y el orden de las filas puede variar):

```text
Name                                             ResourceGroup      Location    Type                                           Status
-----------------------------------------------  -----------------  ----------  ---------------------------------------------  ---------
srch-contosoretail-x7k2q                         rg-contoso-retail  eastus      Microsoft.Search/searchServices                Succeeded
ais-contosoretail-x7k2q                          rg-contoso-retail  eastus      Microsoft.CognitiveServices/accounts           Succeeded
stcontosoretailx7k2q                             rg-contoso-retail  eastus      Microsoft.Storage/storageAccounts              Succeeded
asp-contosoretail-x7k2q                          rg-contoso-retail  eastus      Microsoft.Web/serverFarms                      Succeeded
func-contosoretail-x7k2q                         rg-contoso-retail  eastus      Microsoft.Web/sites                            Succeeded
ais-contosoretail-x7k2q/aip-contosoretail-x7k2q  rg-contoso-retail  eastus      Microsoft.CognitiveServices/accounts/projects  Succeeded
```

Qué es cada fila:

| Nombre                                                | Tipo                                            | Descripción |
| ----------------------------------------------------- | ----------------------------------------------- | ----------- |
| `srch-contosoretail-{suffix}`                         | `Microsoft.Search/searchServices`               | Servicio de búsqueda (Foundry IQ): sirve el catálogo de productos a `MarketingAgent` (Lab 4) |
| `ais-contosoretail-{suffix}`                          | `Microsoft.CognitiveServices/accounts`          | Recurso de Foundry: AI Services + proyectos Foundry con GPT-5.1 |
| `stcontosoretail{suffix}`                             | `Microsoft.Storage/storageAccounts`             | Almacenamiento para la Function App |
| `asp-contosoretail-{suffix}`                          | `Microsoft.Web/serverFarms`                     | Plan de hosting Flex Consumption |
| `func-contosoretail-{suffix}`                         | `Microsoft.Web/sites`                           | API de Contoso Retail (.NET 10, dotnet-isolated) |
| `ais-contosoretail-{suffix}/aip-contosoretail-{suffix}` | `Microsoft.CognitiveServices/accounts/projects` | Proyecto de Foundry (aparece como hijo del recurso de Foundry): tu proyecto de trabajo en Foundry |

> **Nota:** Los despliegues de modelos (`gpt-deployment` con GPT-5.1 y `embedding-deployment`) pertenecen al recurso de Foundry y no aparecen en esta lista. Para comprobarlos, ejecuta `az cognitiveservices account deployment list --resource-group rg-contoso-retail --name ais-contosoretail-{suffix} --output table`.

> **Nota:** El Toolbox de Web Search y la base de conocimiento de Foundry IQ que usa `MarketingAgent` no aparecen aquí: no son recursos ARM, se crean automáticamente al ejecutar `JulieDeployer` (llamada de data-plane, igual que la creación de agentes).

> **Nota:** El `{suffix}` es un identificador único de 5 caracteres. El script lo genera al azar cuando crea el grupo de recursos y lo guarda en el tag `suffix` del grupo, así que si lo ejecutas de nuevo sobre el mismo grupo, actualiza los mismos recursos. Esto garantiza que los nombres de recursos no colisionen entre participantes.

> **¿Quieres empezar de cero?** Elimina el grupo de recursos **completo** (`az group delete --name rg-contoso-retail --yes`) y vuelve a ejecutar el script: crea el grupo con un sufijo nuevo, así que todos los recursos reciben nombres nuevos. No elimines solo el recurso de Foundry para volver a crearlo con el mismo nombre: Julie (un agente hospedado) no funciona en un recurso de Foundry creado de nuevo con el nombre de uno eliminado. Consulta [Limpieza y redespliegue de Microsoft Foundry](setup/solucion-problemas-foundry.md).

---

### Gestión del Codespace

#### Pausar (para conservar horas gratuitas)

El Codespace se pausa automáticamente tras **30 minutos de inactividad**. También puedes pausarlo manualmente desde la pestaña Codespaces en GitHub. Tus archivos y configuración se conservan entre sesiones.

#### Retomar una sesión guardada

- Ve al repositorio en GitHub → **Code** → **Codespaces** → haz clic en tu Codespace existente.
- El entorno reabre en pocos segundos con todo tal como lo dejaste.
- Verifica que la sesión de Azure CLI sigue activa con `az account show`. Si expiró, repite el Paso 5.

#### Borrar al finalizar el taller

Para liberar las horas de tu cuota:
- Ve a `github.com/codespaces`
- Busca tu Codespace → clic en `···` → **Delete**.

> ⚠️ Al borrar el Codespace se pierden los cambios locales no commiteados. Si modificaste los `appsettings.json` y quieres guardarlos, cópialos en un lugar seguro antes de borrar.

#### Horas gratuitas disponibles

GitHub ofrece **120 horas/mes** gratuitas en máquinas de 2-core para cuentas personales. Un taller de 8 horas consume solo el 7% del límite mensual.

---

## Estructura del código

```
labs/foundry/
├── setup.md                               ← Guía de setup en máquina local
├── codespaces-setup.md                    ← Este archivo (guía Codespaces — recomendada)
├── lab03-anders-executor-agent.md         ← Lab 3: Agente Anders
├── lab04-julie-planner-agent.md           ← Lab 4: Agente Julie
├── setup/
│   ├── op-flex/                           ← ⭐ Opción recomendada (Flex Consumption / Linux)
│   │   ├── main.bicep
│   │   ├── storage-rbac.bicep
│   │   ├── deploy.ps1                     ← Script para máquina local (Windows/macOS/Linux)
│   │   └── deployFromAzure.ps1            ← Script para Codespaces / Azure Cloud Shell
│   └── op-consumption/                    ← Opción clásica (Consumption Y1 / Windows)
│       ├── main.bicep
│       ├── storage-rbac.bicep
│       └── deploy.ps1
└── code/
    ├── api/
    │   └── FxContosoRetail/               ← Azure Function (API)
    │       ├── FxContosoRetail.cs         ← Endpoints: HolaMundo, OrdersReporter, SqlExecutor
    │       ├── Program.cs
    │       ├── Models/
    │       └── ...
    ├── agents/
    │   ├── AndersDeployer/                ← Console App: Agente Anders (kind: prompt + OpenAPI tool)
    │   │   └── ms-foundry/
    │   │       ├── Program.cs
    │   │       └── appsettings.json
    │   ├── JulieDeployer/                 ← Console App: despliega los agentes + chat con Julie
    │   │   ├── Program.cs                 ← Crea el Toolbox y la base de conocimiento de Foundry IQ, crea SqlAgent/MarketingAgent, despliega Julie, asigna RBAC
    │   │   ├── SqlAgent.cs                ← Sub-agente: genera T-SQL a partir de lenguaje natural
    │   │   ├── MarketingAgent.cs          ← Sub-agente: genera mensajes con Web Search (Toolbox) y el catálogo de productos (Foundry IQ)
    │   │   ├── db-structure.txt           ← DDL de la BD inyectada en SqlAgent
    │   │   └── appsettings.json
    │   └── JulieHosted/                   ← La propia Julie (kind: hosted, Microsoft Agent Framework)
    │       ├── Program.cs                 ← Orquestación en código, protocolo Responses
    │       ├── hosted.csproj
    │       └── appsettings.json
    └── tests/
        ├── bruno/                         ← Colección Bruno (REST client)
        │   ├── bruno.json
        │   ├── OrdersReporter.bru
        │   └── environments/
        │       └── local.bru
        └── http/
            └── FxContosoRetail.http       ← Archivo .http (VS Code REST Client)
```

---

## Laboratorios

| Lab   | Archivo                                                   | Descripción                                                  |
| ----- | --------------------------------------------------------- | ------------------------------------------------------------ |
| Lab 3 | [Anders — Executor Agent](lab03-anders-executor-agent.md) | Crear el agente ejecutor que genera reportes e interactúa con servicios de Contoso Retail. |
| Lab 4 | [Julie — Planner Agent](lab04-julie-planner-agent.md)     | Crear el agente orquestador de campañas de marketing usando el patrón workflow con sub-agentes (SqlAgent, MarketingAgent), herramienta OpenAPI, Web Search y un catálogo de productos servido por Foundry IQ. |

---

## Siguiente paso

Una vez completado el setup, continúa con el [Lab 3 — Anders (Executor Agent)](lab03-anders-executor-agent.md).
