@echo off
setlocal
cd /d "%~dp0"
title Instalar Concentrica

if not exist "Concentrica.exe" (
    echo No se encontro Concentrica.exe junto a este archivo.
    echo Descomprime todo el ZIP en una carpeta y vuelve a intentarlo.
    pause
    exit /b 1
)

rem Instalacion solo para el usuario actual: no pide permisos de administrador.
set "DESTINO=%LOCALAPPDATA%\Programs\Concentrica"
if not exist "%DESTINO%" mkdir "%DESTINO%"
copy /Y "Concentrica.exe" "%DESTINO%\Concentrica.exe" >nul
if errorlevel 1 (
    echo No se pudo copiar. Si Concentrica esta abierta, cierrala e intenta de nuevo.
    pause
    exit /b 1
)
copy /Y "Desinstalar.bat" "%DESTINO%\Desinstalar.bat" >nul

powershell -NoProfile -ExecutionPolicy Bypass -Command "$d=Join-Path $env:LOCALAPPDATA 'Programs\Concentrica'; $w=New-Object -ComObject WScript.Shell; foreach($c in [Environment]::GetFolderPath('Desktop'),[Environment]::GetFolderPath('Programs')){ $a=$w.CreateShortcut((Join-Path $c 'Concentrica.lnk')); $a.TargetPath=Join-Path $d 'Concentrica.exe'; $a.WorkingDirectory=$d; $a.Description='Analizador de concentricidad de soldadura'; $a.Save() }"
if errorlevel 1 echo Aviso: no se pudieron crear los accesos directos.

echo Concentrica quedo instalada. Tienes accesos en el escritorio y en el menu Inicio.
echo.
start "" "%DESTINO%\Concentrica.exe"
pause
