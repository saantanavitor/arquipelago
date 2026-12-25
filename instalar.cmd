@echo off
setlocal
set "ORIGEM=%~dp0"
set "CFG=%USERPROFILE%\.config\yasb"
set "APP=%USERPROFILE%\.config\windows-ilhas"
set "YASBC=%ProgramFiles%\YASB\yasbc.exe"

echo [1/4] Instalando o YASB (aceite o pedido de administrador)...
if not exist "%YASBC%" winget install --id AmN.yasb -e --source winget --silent --accept-source-agreements --accept-package-agreements
if not exist "%YASBC%" goto falhou

echo [2/4] Copiando a configuracao...
if not exist "%APP%" mkdir "%APP%"
rem Guarda a configuracao que ja existia, so na primeira vez.
if exist "%CFG%\config.yaml" if not exist "%APP%\instalado.txt" xcopy "%CFG%" "%APP%\yasb-anterior\" /e /i /q /y >nul
if not exist "%CFG%" mkdir "%CFG%"
copy /y "%ORIGEM%yasb\config.yaml" "%CFG%\" >nul || goto falhou
copy /y "%ORIGEM%yasb\styles.css" "%CFG%\" >nul || goto falhou
echo ok> "%APP%\instalado.txt"

echo [3/4] Abrindo a barra...
"%YASBC%" enable-autostart >nul
call "%ORIGEM%windows\barra-do-windows.cmd" esconder
"%YASBC%" stop >nul 2>&1
"%YASBC%" start >nul

echo [4/4] Tecla Windows (aceite o pedido de administrador)...
if /i "%~1"=="sem-tecla" (echo Pulei: a busca abre pela lupa.) else call "%ORIGEM%windows\tecla-windows.cmd" busca
echo Pronto.
exit /b 0

:falhou
echo Nao deu certo. Veja a mensagem acima e rode de novo.
exit /b 1
