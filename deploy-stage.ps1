# Deploys the current source to the STAGE site only (NopAbc_Test, C:\NopAbc_Test).
# Run in an elevated PowerShell from the repo root on the web server.
# deploy.ps1 is for LIVE only and is not used here.

$ErrorActionPreference = 'Stop'

Import-Module WebAdministration

$stageSite   = 'NopAbc_Test'
$stageFolder = 'C:\NopAbc_Test'
$buildFolder = 'C:\NopAbc_Stage_Build'
$liveFolder  = 'C:\NopAbc'

# Safety: never run this against the live folder.
if ((Resolve-Path $stageFolder).Path -ieq (Resolve-Path $liveFolder).Path) {
    throw 'Stage folder points at the live folder. Stopping.'
}

$stagePool = (Get-Item "IIS:\Sites\$stageSite").applicationPool
Write-Host "Stage site: $stageSite  app pool: $stagePool  folder: $stageFolder"

# 1. Build the whole solution (this also builds every plugin). Stop if it fails.
dotnet build src/NopCommerce.sln -c Release
if ($LASTEXITCODE -ne 0) { throw 'Build failed. Stage was NOT changed.' }

# 2. Publish to a temporary folder without rebuilding. Stop if it fails.
if (Test-Path $buildFolder) { Remove-Item -Recurse -Force $buildFolder }
dotnet publish -c Release ./src/Presentation/Nop.Web/Nop.Web.csproj --no-build --no-restore -o $buildFolder
if ($LASTEXITCODE -ne 0) { throw 'Publish failed. Stage was NOT changed.' }

# 3. Stop stage, replace its code, and keep its App_Data and logs.
Stop-WebAppPool -Name $stagePool
Write-Host 'Stage app pool stopped.'

if (Test-Path "$stageFolder\Plugins") { Remove-Item -Recurse -Force "$stageFolder\Plugins" }

robocopy $buildFolder $stageFolder /E /XD App_Data logs /NFL /NDL /NJH /NJS | Out-Null
# robocopy exit codes 0-7 mean success; 8 or higher means failure.
if ($LASTEXITCODE -ge 8) { throw "Copy to stage failed (robocopy exit $LASTEXITCODE)." }

# 4. Start stage again.
Start-WebAppPool -Name $stagePool
Write-Host 'Stage app pool started. Check https://stage (your stage URL) and the event log if it fails.'
