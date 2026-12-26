<#
.SYNOPSIS
    Publica Concentrica como ejecutable autonomo de archivo unico y arma el ZIP para compartir.

.DESCRIPTION
    Genera publish/Concentrica.exe (incluye .NET: quien lo recibe no instala nada).
    Con -Zip arma ademas publish/Concentrica-<version>-<runtime>.zip con el instalador por usuario.

.EXAMPLE
    ./publish.ps1
    ./publish.ps1 -Zip
#>
param(
    [string]$Runtime = "win-x64",
    [string]$Output = "publish",
    [string]$Configuration = "Release",
    [string]$Version = "",
    [switch]$Zip
)

$ErrorActionPreference = "Stop"
$proyecto = Join-Path $PSScriptRoot "Soldadura.App/Soldadura.App.csproj"
if (-not [IO.Path]::IsPathRooted($Output)) { $Output = Join-Path $PSScriptRoot $Output }

if (-not $Version) {
    $Version = ([xml](Get-Content $proyecto -Raw)).SelectSingleNode("//Version").InnerText
}

Write-Host "Publicando Concentrica $Version ($Runtime)..." -ForegroundColor Cyan

# ReadyToRun precompila para abrir mas rapido. Sin compresion interna el .exe ocupa mas en disco,
# pero abre antes y usa ~75 MB menos de memoria; el ZIP de descarga pesa lo mismo.
dotnet publish $proyecto -c $Configuration -r $Runtime --self-contained true `
    -p:PublishSingleFile=true `
    -p:IncludeNativeLibrariesForSelfExtract=true `
    -p:EnableCompressionInSingleFile=false `
    -p:PublishReadyToRun=true `
    -p:SatelliteResourceLanguages=es `
    -p:DebugType=none `
    "-p:Version=$Version" `
    -o $Output --nologo -v q
if ($LASTEXITCODE -ne 0) { throw "dotnet publish fallo con codigo $LASTEXITCODE." }

$exe = Join-Path $Output "Concentrica.exe"
if (-not (Test-Path $exe)) { throw "No se genero $exe." }
Write-Host ("Ejecutable: {0} ({1:N0} MB)" -f $exe, ((Get-Item $exe).Length / 1MB)) -ForegroundColor Green

if ($Zip) {
    $archivo = Join-Path $Output "Concentrica-$Version-$Runtime.zip"
    $extras = Get-ChildItem (Join-Path $PSScriptRoot "distribucion") -File | ForEach-Object FullName
    Compress-Archive -Path (@($exe) + $extras) -DestinationPath $archivo -Force
    Write-Host "Paquete:    $archivo" -ForegroundColor Green
}
