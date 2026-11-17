# Run from PowerShell: .\start.ps1
[CmdletBinding()]
param(
    [switch]$ForceLogin
)

foreach ($command in @('az', 'dotnet')) {
    if (-not (Get-Command $command -ErrorAction SilentlyContinue)) {
        throw "Required command '$command' was not found. Install it and reopen PowerShell."
    }
}

# Read only TenantId: config.json contains comments, which Windows PowerShell's
# ConvertFrom-Json does not support. Never print the configuration or access token.
$configPath = Join-Path $PSScriptRoot 'Mayflower.API\config.json'
$tenantLine = Get-Content -LiteralPath $configPath -ErrorAction Stop |
    Where-Object { $_ -match '^\s*"TenantId"\s*:\s*"([0-9a-fA-F-]{36})"' } |
    Select-Object -First 1
if (-not $tenantLine -or $tenantLine -notmatch '"TenantId"\s*:\s*"([0-9a-fA-F-]{36})"') {
    throw "A valid TenantId is required in $configPath."
}
$tenantId = $Matches[1]

function Test-KeyVaultLogin {
    # Native CLI failures are expected here when the cached login has expired.
    $ErrorActionPreference = 'Continue'
    & az account get-access-token --tenant $tenantId --resource https://vault.azure.net --query expiresOn -o tsv *> $null
    return ($LASTEXITCODE -eq 0)
}

if ($ForceLogin -or -not (Test-KeyVaultLogin)) {
    Write-Host 'Azure login is needed. Complete the sign-in prompt using your Key Vault account.'
    & az login --tenant $tenantId --scope https://vault.azure.net/.default --output none
    if ($LASTEXITCODE -ne 0) {
        throw 'Azure login failed. The API has not been started.'
    }
    if (-not (Test-KeyVaultLogin)) {
        throw 'Could not obtain a Key Vault token after login. The API has not been started.'
    }
}

Write-Host 'Azure login verified. Starting Mayflower.API (Ctrl+C to stop).'
Push-Location $PSScriptRoot
try {
    & dotnet run --project .\Mayflower.API\Mayflower.API.csproj --launch-profile Mayflower.API
    $apiExitCode = $LASTEXITCODE
}
finally {
    Pop-Location
}
exit $apiExitCode
