@echo off
rem A primeira versao do Arquipelago usava o YASB. Se foi ela que o ligou, desliga e devolve a configuracao anterior.
setlocal
set "CFG=%USERPROFILE%\.config\yasb"
set "APP=%USERPROFILE%\.config\arquipelago"
set "YASBC=%ProgramFiles%\YASB\yasbc.exe"
if not exist "%APP%\instalado.txt" exit /b 0
if exist "%YASBC%" "%YASBC%" disable-autostart >nul 2>&1
if exist "%YASBC%" "%YASBC%" stop >nul 2>&1
if not exist "%APP%\ultima" mkdir "%APP%\ultima"
for %%f in (config.yaml styles.css) do if exist "%CFG%\%%f" move /y "%CFG%\%%f" "%APP%\ultima\" >nul
if exist "%APP%\yasb-anterior\config.yaml" xcopy "%APP%\yasb-anterior" "%CFG%\" /e /i /q /y >nul && rmdir /s /q "%APP%\yasb-anterior"
del "%APP%\instalado.txt"
echo O YASB nao e mais usado. Para remover: winget uninstall --id AmN.yasb -e
exit /b 0
