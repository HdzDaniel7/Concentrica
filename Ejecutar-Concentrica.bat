@echo off
setlocal
cd /d "%~dp0"
title Concentrica

rem 1) Ejecutable junto a este archivo o recien compilado.
for %%E in ("Concentrica.exe" "publish\Concentrica.exe") do (
    if exist "%%~E" (
        start "" "%%~E"
        exit /b 0
    )
)

rem 2) Codigo fuente con SDK: compilar una sola vez y abrir.
if not exist "publish.ps1" goto :descargar
where dotnet >nul 2>nul
if errorlevel 1 goto :descargar

echo Primera vez: preparando Concentrica. Tarda uno o dos minutos.
echo Las siguientes veces abrira directamente.
echo.
powershell -NoProfile -ExecutionPolicy Bypass -File "publish.ps1"
if errorlevel 1 goto :error
start "" "publish\Concentrica.exe"
exit /b 0

:descargar
echo Falta el programa Concentrica.exe en esta carpeta.
echo.
echo Se abrira la pagina de descargas. Baja el archivo ZIP mas reciente,
echo descomprimelo y abre Instalar.bat o Concentrica.exe.
echo.
pause
start "" "https://github.com/HdzDaniel7/Concentrica/releases/latest"
exit /b 1

:error
echo.
echo No se pudo preparar el programa. Revisa el mensaje de arriba.
echo Se necesita el SDK de .NET 10: https://dotnet.microsoft.com/download/dotnet/10.0
echo.
pause
exit /b 1
