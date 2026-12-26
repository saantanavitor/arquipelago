@echo off
rem Uso: desinstalar.cmd [sem-tecla]   (sem-tecla: nao mexe na tecla Windows)
setlocal
set "APP=%USERPROFILE%\.config\arquipelago"
set "EXE=%APP%\app\Arquipelago.exe"

echo Devolvendo a barra e a tecla Windows...
if exist "%EXE%" "%EXE%" --fechar
reg delete "HKCU\Software\Microsoft\Windows\CurrentVersion\Run" /v Arquipelago /f >nul 2>&1
call "%~dp0windows\inicio-rapido.cmd" desligar
call "%~dp0windows\yasb-antigo.cmd"
call "%~dp0windows\barra-do-windows.cmd" mostrar
if /i not "%~1"=="sem-tecla" call "%~dp0windows\tecla-windows.cmd" normal
if exist "%EXE%" rmdir /s /q "%APP%\app"
echo Pronto. Suas escolhas (apps da barra, icones) continuam em %APP%
exit /b 0
