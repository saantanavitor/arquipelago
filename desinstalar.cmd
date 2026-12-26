@echo off
setlocal
set "CFG=%USERPROFILE%\.config\yasb"
set "APP=%USERPROFILE%\.config\arquipelago"
set "YASBC=%ProgramFiles%\YASB\yasbc.exe"

echo Devolvendo a barra e a tecla Windows...
call "%~dp0windows\barra-do-windows.cmd" mostrar
"%YASBC%" disable-autostart >nul
"%YASBC%" stop >nul
call "%~dp0windows\tecla-windows.cmd" normal
rem A configuracao usada fica guardada em %APP%\ultima e a que existia antes volta.
if not exist "%APP%\ultima" mkdir "%APP%\ultima"
if exist "%APP%\instalado.txt" for %%f in (config.yaml styles.css) do if exist "%CFG%\%%f" move /y "%CFG%\%%f" "%APP%\ultima\" >nul
if exist "%APP%\yasb-anterior\config.yaml" xcopy "%APP%\yasb-anterior" "%CFG%\" /e /i /q /y >nul
if exist "%APP%\yasb-anterior" rmdir /s /q "%APP%\yasb-anterior"
if exist "%APP%\instalado.txt" del "%APP%\instalado.txt"
echo Pronto. Para remover tambem o programa: winget uninstall --id AmN.yasb -e
exit /b 0
