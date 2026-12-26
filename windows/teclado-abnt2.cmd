@echo off
rem Deixa so o teclado Portugues (Brasil, ABNT2): sem outro instalado, nao ha para onde trocar.
rem Vale para a sua conta e, com permissao de administrador, para a tela de entrada do Windows.
rem Desfazer: apague o arquivo teclado-abnt2 e adicione os teclados em Configuracoes, Idioma.
setlocal
set "APP=%USERPROFILE%\.config\arquipelago"
set "BK=%APP%\backup-registro"
if not exist "%BK%" mkdir "%BK%"
if not exist "%BK%\teclado.reg" reg export "HKCU\Keyboard Layout" "%BK%\teclado.reg" /y >nul
if not exist "%BK%\teclado-entrada.reg" reg export "HKU\.DEFAULT\Keyboard Layout" "%BK%\teclado-entrada.reg" /y >nul

powershell -NoProfile -Command "$l = Get-WinUserLanguageList; $n = New-WinUserLanguageList pt-BR; $p = $l | Where-Object LanguageTag -eq 'pt-BR' | Select-Object -First 1; if ($p) { $n.Clear(); $n.Add($p) }; $n[0].InputMethodTips.Clear(); $n[0].InputMethodTips.Add('0416:00010416'); Set-WinUserLanguageList $n -Force; Set-WinDefaultInputMethodOverride -InputTip '0416:00010416'" || exit /b 1
rem Desliga os atalhos que trocam de teclado (Alt + Shift e Ctrl + Shift).
for %%v in ("Hotkey" "Language Hotkey" "Layout Hotkey") do reg add "HKCU\Keyboard Layout\Toggle" /v %%v /t REG_SZ /d 3 /f >nul
type nul > "%APP%\teclado-abnt2"
echo Sua conta: so ABNT2.

set "REGFILE=%BK%\entrada-abnt2.reg"
> "%REGFILE%" echo Windows Registry Editor Version 5.00
>>"%REGFILE%" echo.
>>"%REGFILE%" echo [-HKEY_USERS\.DEFAULT\Keyboard Layout\Preload]
>>"%REGFILE%" echo [HKEY_USERS\.DEFAULT\Keyboard Layout\Preload]
>>"%REGFILE%" echo "1"="d0010416"
>>"%REGFILE%" echo [HKEY_USERS\.DEFAULT\Keyboard Layout\Substitutes]
>>"%REGFILE%" echo "d0010416"="00010416"
echo Tela de entrada: aceite o pedido de administrador...
powershell -NoProfile -Command "try { $p = Start-Process reg.exe -Verb RunAs -WindowStyle Hidden -Wait -PassThru -ArgumentList ('import \"' + $env:REGFILE + '\"'); exit $p.ExitCode } catch { exit 1 }"
if errorlevel 1 echo Tela de entrada: ficou como estava, faltou a permissao.& exit /b 0
echo Tela de entrada: so ABNT2.
exit /b 0
