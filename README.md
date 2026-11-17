# msgapigen01
Personal Projects API using GraphQL for .NET

efcore

graphql .net

Uses ASP.NET Core authentication to get user's identity out of a JWT. 

In MSConfigHelper  
 ClientURLs  AuthServerUrl  MSGGenDB01 need setting.  
 
MSGGenDB01 is the db connection string.  
ClientURLs is list of client domains.  
AuthServerUrl is... the auth server url.  
 
Currently they're being set with values from keyvault.

To run the API locally, use the startup script from the repository root:

```powershell
.\start.ps1
```

The script reads the tenant from `Mayflower.API/config.json`, checks whether Azure
CLI can obtain a Key Vault token, opens sign-in if needed, then starts the API.
Complete any sign-in prompt with an account that can read the vault's secrets.
Azure CLI and the .NET SDK must be installed. To request a fresh sign-in, run
`.\start.ps1 -ForceLogin`.

If PowerShell blocks unsigned scripts, allow this launch only with:

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\start.ps1
```

Startup uses `DefaultAzureCredential`, which supports Azure CLI and Visual Studio
sign-ins locally and managed identity when deployed. If Visual Studio authentication
times out, the credential chain can continue to the Azure CLI login. The signed-in
account still needs permission to read the vault's secrets.
