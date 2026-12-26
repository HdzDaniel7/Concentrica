@echo off
setlocal
cd /d "%~dp0"
title Crear ejecutable de Concentrica

where dotnet >nul 2>nul
if errorlevel 1 (
    echo Se necesita el SDK de .NET 10: https://dotnet.microsoft.com/download/dotnet/10.0
    echo.
    pause
    exit /b 1
)

echo Compilando y armando el paquete para compartir...
powershell -NoProfile -ExecutionPolicy Bypass -File "publish.ps1" -Zip
if errorlevel 1 (
    echo.
    echo No se pudo compilar. Si Concentrica esta abierta, cierrala e intenta de nuevo.
    pause
    exit /b 1
)

echo.
echo LISTO. En la carpeta "publish" quedaron:
echo   - Concentrica.exe : el programa
echo   - el archivo ZIP  : para compartir con otras personas
echo.
pause
