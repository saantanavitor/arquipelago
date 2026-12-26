@echo off
rem Uso: inicio-rapido.cmd ligar ou desligar
rem   ligar:    o Agendador de Tarefas abre o Arquipelago assim que voce entra no Windows,
rem             sem esperar a fila dos programas de inicializacao
rem   desligar: desfaz
rem O programa roda com as permissoes normais; so criar ou apagar a tarefa pede administrador.
setlocal
set "TAREFA=Arquipelago"
set "EXE=%USERPROFILE%\.config\arquipelago\app\Arquipelago.exe"
set "XML=%TEMP%\arquipelago-tarefa.xml"
set "TEM="
"%SystemRoot%\System32\schtasks.exe" /query /tn "%TAREFA%" >nul 2>&1 && set "TEM=1"

if /i "%~1"=="ligar" goto ligar
if /i "%~1"=="desligar" goto desligar
echo Use: %~nx0 ligar ou desligar
exit /b 2

:ligar
if defined TEM echo O inicio rapido ja esta ligado.& exit /b 0
powershell -NoProfile -Command "$id = [Security.Principal.WindowsIdentity]::GetCurrent().User.Value; $exe = [Security.SecurityElement]::Escape($env:EXE); $x = '<?xml version=\"1.0\" encoding=\"UTF-16\"?><Task version=\"1.2\" xmlns=\"http://schemas.microsoft.com/windows/2004/02/mit/task\"><Triggers><LogonTrigger><UserId>' + $id + '</UserId></LogonTrigger></Triggers><Principals><Principal id=\"Eu\"><UserId>' + $id + '</UserId><LogonType>InteractiveToken</LogonType><RunLevel>LeastPrivilege</RunLevel></Principal></Principals><Settings><MultipleInstancesPolicy>IgnoreNew</MultipleInstancesPolicy><DisallowStartIfOnBatteries>false</DisallowStartIfOnBatteries><StopIfGoingOnBatteries>false</StopIfGoingOnBatteries><ExecutionTimeLimit>PT0S</ExecutionTimeLimit><Priority>4</Priority></Settings><Actions Context=\"Eu\"><Exec><Command>' + $exe + '</Command><Arguments>--inicio</Arguments></Exec></Actions></Task>'; [IO.File]::WriteAllText($env:XML, $x, [Text.Encoding]::Unicode)" || exit /b 1
set ARGS=/create /tn "%TAREFA%" /xml "%XML%" /f
call :admin
set "R=%ERRORLEVEL%"
del "%XML%" >nul 2>&1
if not "%R%"=="0" exit /b 1
echo Feito. Vale a partir da proxima vez que voce ligar o PC.
exit /b 0

:desligar
if not defined TEM exit /b 0
set ARGS=/delete /tn "%TAREFA%" /f
call :admin || exit /b 1
echo Inicio rapido desligado.
exit /b 0

:admin
rem So o comando schtasks roda como administrador.
powershell -NoProfile -Command "try { $p = Start-Process ($env:SystemRoot + '\System32\schtasks.exe') -Verb RunAs -WindowStyle Hidden -Wait -PassThru -ArgumentList $env:ARGS; exit $p.ExitCode } catch { exit 1 }"
if errorlevel 1 echo Nao deu para mudar o inicio rapido: faltou a permissao de administrador.& exit /b 1
exit /b 0
