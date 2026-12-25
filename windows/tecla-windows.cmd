@echo off
rem Uso: tecla-windows.cmd busca ou normal
rem   busca:  tecla Windows esquerda vira F24 (abre a busca); tecla Menu vira tecla Windows
rem   normal: desfaz
rem Usa o "Scancode Map" do Windows. Nenhum programa fica aberto. Vale depois de reiniciar.
setlocal
set "CHAVE=HKLM\SYSTEM\CurrentControlSet\Control\Keyboard Layout"
set "MAPA=00000000000000000300000076005BE05BE05DE000000000"
set "ATUAL="
for /f "tokens=2*" %%a in ('reg query "%CHAVE%" /v "Scancode Map" 2^>nul ^| "%SystemRoot%\System32\find.exe" "REG_BINARY"') do set "ATUAL=%%b"
rem A linha do reg e "Scancode Map REG_BINARY valor": o nome tem espaco, entao sobra o tipo.
if defined ATUAL set "ATUAL=%ATUAL:REG_BINARY=%"
if defined ATUAL set "ATUAL=%ATUAL: =%"

if /i "%~1"=="busca" goto busca
if /i "%~1"=="normal" goto normal
echo Use: %~nx0 busca ou normal
exit /b 2

:busca
if /i "%ATUAL%"=="%MAPA%" echo A tecla Windows ja abre a busca.& exit /b 0
if defined ATUAL echo Este PC ja tem outra troca de teclas. Nao mexi nela.& exit /b 3
set REGARGS=add "%CHAVE%" /v "Scancode Map" /t REG_BINARY /d %MAPA% /f
call :admin || exit /b 1
echo Feito. Reinicie o PC para valer.
exit /b 0

:normal
if not defined ATUAL echo A tecla Windows ja esta normal.& exit /b 0
if /i not "%ATUAL%"=="%MAPA%" echo A troca de teclas deste PC nao e a nossa. Nao mexi nela.& exit /b 3
set REGARGS=delete "%CHAVE%" /v "Scancode Map" /f
call :admin || exit /b 1
echo Feito. Reinicie o PC para valer.
exit /b 0

:admin
rem So o comando reg roda como administrador.
powershell -NoProfile -Command "try { $p = Start-Process reg.exe -Verb RunAs -WindowStyle Hidden -Wait -PassThru -ArgumentList $env:REGARGS; exit $p.ExitCode } catch { exit 1 }"
if errorlevel 1 echo Nao deu para mudar a tecla: faltou a permissao de administrador.& exit /b 1
exit /b 0
