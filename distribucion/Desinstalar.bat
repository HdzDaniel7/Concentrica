@echo off
setlocal
title Desinstalar Concentrica
echo Se quitara el programa Concentrica de este usuario.
echo Tus estudios guardados NO se borran.
echo.
choice /C SN /M "Continuar"
if errorlevel 2 exit /b 0

powershell -NoProfile -ExecutionPolicy Bypass -Command "foreach($c in [Environment]::GetFolderPath('Desktop'),[Environment]::GetFolderPath('Programs')){ Remove-Item (Join-Path $c 'Concentrica.lnk') -ErrorAction SilentlyContinue }"
del /Q "%LOCALAPPDATA%\Programs\Concentrica\Concentrica.exe"
if exist "%LOCALAPPDATA%\Programs\Concentrica\Concentrica.exe" (
    echo No se pudo quitar. Cierra Concentrica e intenta de nuevo.
) else (
    echo Listo.
)
pause
