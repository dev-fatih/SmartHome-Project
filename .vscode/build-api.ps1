$ErrorActionPreference = 'SilentlyContinue'

# Stop any previously running SmartHome.Api instance so output DLLs are never locked
Get-CimInstance Win32_Process -Filter "Name='dotnet.exe' OR Name='SmartHome.Api.exe'" |
    Where-Object { $_.CommandLine -like '*SmartHome.Api*' } |
    ForEach-Object { Stop-Process -Id $_.ProcessId -Force }

Start-Sleep -Milliseconds 150

$ErrorActionPreference = 'Continue'
$projPath = Join-Path $PSScriptRoot '..\SmartHome.Api\SmartHome.Api.csproj'
& dotnet build $projPath /property:GenerateFullPaths=true /nologo
exit $LASTEXITCODE
