$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $MyInvocation.MyCommand.Path
$archive = Join-Path $root "IVSFAuto-starter.zip"
$source = Join-Path $root ".build\source"
$out = Join-Path $root "artifacts\PROGE"
if (-not (Test-Path $archive)) { throw "IVSFAuto-starter.zip not found." }
if (Test-Path $source) { Remove-Item $source -Recurse -Force }
New-Item -ItemType Directory -Force -Path $source | Out-Null
Expand-Archive -LiteralPath $archive -DestinationPath $source -Force
Get-ChildItem $source -Recurse -File | Select-Object FullName, Length | Format-Table -AutoSize
$project = Get-ChildItem $source -Recurse -Filter *.csproj | Select-Object -First 1
if (-not $project) { throw "No .csproj found. Upload the complete IVSFAuto source folder, including its .csproj, then run this script again." }
Write-Host "Project: $($project.FullName)"
dotnet restore $project.FullName
dotnet build $project.FullName -c Release --no-restore
dotnet publish $project.FullName -c Release -r win-x64 --self-contained false -o $out
Write-Host "Build completed: $out"
