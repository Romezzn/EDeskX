@echo off
rem Devuelve la barra de tareas y los iconos originales de Windows.
"%~dp0app\EDeskX.exe" --restore
echo Escritorio de Windows restaurado.
timeout /t 3 >nul
