param([string]$Destination=(Join-Path $PSScriptRoot 'dist'),[string]$PackageSource='')
$ErrorActionPreference='Stop'
$env:MSBuildEnableWorkloadResolver='false'
$env:DOTNET_CLI_TELEMETRY_OPTOUT='1'
$params=@('-c','Release','-r','win-x64','--self-contained','false','-p:PublishSingleFile=true','-p:UseSharedCompilation=false','-p:NuGetAudit=false')
if($PackageSource){$params+=@('--source',$PackageSource)}
$null=New-Item -ItemType Directory -Force -Path $Destination
$destinationPath=(Resolve-Path $Destination).Path
dotnet publish (Join-Path $PSScriptRoot 'Dawn\Dawn.csproj') @params -o $destinationPath
if($LASTEXITCODE -ne 0){throw '工作台构建失败'}
$exe=Join-Path $destinationPath 'Dawn.exe'
$zip=Join-Path $PSScriptRoot 'Setup\payload.zip'
Compress-Archive -LiteralPath $exe -DestinationPath $zip -Force -CompressionLevel Optimal
dotnet publish (Join-Path $PSScriptRoot 'Setup\Setup.csproj') @params -o $destinationPath
if($LASTEXITCODE -ne 0){throw '安装包构建失败'}
Get-FileHash -LiteralPath $exe,(Join-Path $destinationPath 'Setup.exe') -Algorithm SHA256 | Select-Object Path,Hash
