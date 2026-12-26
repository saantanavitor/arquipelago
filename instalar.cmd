@echo off
rem Uso: instalar.cmd [sem-tecla]
setlocal
set "ORIGEM=%~dp0"
set "APP=%USERPROFILE%\.config\arquipelago"
set "EXE=%APP%\app\Arquipelago.exe"
set "NOVO=%TEMP%\arquipelago-novo"
set "RUN=HKCU\Software\Microsoft\Windows\CurrentVersion\Run"
set "DOTNET_CLI_TELEMETRY_OPTOUT=1"
set "DOTNET_NOLOGO=1"

echo [1/4] Procurando o .NET da Microsoft...
call :sdk
if not defined DOTNET winget install --id Microsoft.DotNet.SDK.8 -e --source winget --silent --accept-source-agreements --accept-package-agreements
if not defined DOTNET call :sdk
if not defined DOTNET echo Nao achei o .NET SDK 8 ou mais novo.& goto falhou

echo [2/4] Montando o programa...
if exist "%NOVO%" rmdir /s /q "%NOVO%"
"%DOTNET%" publish "%ORIGEM%dock\Dock.csproj" -c Release -o "%NOVO%" -v q || goto falhou
if not exist "%NOVO%\Arquipelago.exe" goto falhou

echo [3/4] Ligando as ilhas...
rem So fecha a versao antiga depois que a nova ficou pronta.
"%NOVO%\Arquipelago.exe" --fechar
call "%ORIGEM%windows\yasb-antigo.cmd"
if not exist "%EXE%" reg add "%RUN%" /v Arquipelago /t REG_EXPAND_SZ /d "\"%%USERPROFILE%%\.config\arquipelago\app\Arquipelago.exe\"" /f >nul
xcopy "%NOVO%" "%APP%\app\" /e /i /q /y >nul || goto falhou
rmdir /s /q "%NOVO%"
call "%ORIGEM%windows\barra-do-windows.cmd" esconder
start "" "%EXE%"

echo [4/4] Inicio rapido e tecla Windows (aceite o pedido de administrador)...
call "%ORIGEM%windows\inicio-rapido.cmd" ligar
if /i "%~1"=="sem-tecla" (echo Pulei: a busca abre com Alt + Espaco.) else call "%ORIGEM%windows\tecla-windows.cmd" busca
echo Pronto.
exit /b 0

:sdk
set "DOTNET="
for %%d in ("%ProgramFiles%\dotnet\dotnet.exe") do if exist "%%~d" for /f "delims=." %%v in ('"%%~d" --list-sdks') do if %%v GEQ 8 set "DOTNET=%%~d"
exit /b 0

:falhou
echo Nao deu certo. Veja a mensagem acima e rode de novo.
exit /b 1
