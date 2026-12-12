<#
.SYNOPSIS
  Publishes Cairo from the external/cairoshell submodule (pinned to the release the extension targets)
  as a self-contained x64 net6 build in .cairo/publish, where the tests look for it.
.EXAMPLE
  ./build-cairo.ps1
  ./build-cairo.ps1 -Out D:\cairo   # then set CAIRO_DIR=D:\cairo
#>
param(
    [string]$Out = (Join-Path $PSScriptRoot '.cairo/publish')
)
$ErrorActionPreference = 'Stop'
$repo = Resolve-Path (Join-Path $PSScriptRoot '../..')
$src = Join-Path $repo 'external/cairoshell'

# Cairo versions itself with Nerdbank.GitVersioning, which needs the submodule's history.
git -C $repo submodule update --init external/cairoshell
if ((git -C $src rev-parse --is-shallow-repository) -eq 'true') { git -C $src fetch --unshallow }
if ($LASTEXITCODE) { throw "git failed ($LASTEXITCODE)" }

if (Test-Path $Out) { Remove-Item $Out -Recurse -Force }
dotnet publish (Join-Path $src 'Cairo Desktop/Cairo Desktop/Cairo Desktop.csproj') `
    -c Release -f net6.0-windows -r win-x64 -p:Platform=x64 `
    --self-contained -p:PublishReadyToRun=true -o $Out
if ($LASTEXITCODE) { throw "dotnet publish failed ($LASTEXITCODE)" }
Write-Host "Cairo published to $Out"
