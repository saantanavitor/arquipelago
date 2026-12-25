@echo off
rem Uso: barra-do-windows.cmd esconder ou mostrar
rem Liga ou desliga "Ocultar automaticamente a barra de tarefas" do proprio Windows.
setlocal
set "ESTADO="
if /i "%~1"=="esconder" set "ESTADO=1"
if /i "%~1"=="mostrar" set "ESTADO=2"
if not defined ESTADO echo Use: %~nx0 esconder ou mostrar& exit /b 2
powershell -NoProfile -Command "Add-Type -Namespace W -Name Bar -MemberDefinition '[StructLayout(LayoutKind.Sequential)] public struct D { public int cb; public IntPtr h; public uint c, e; public int l, t, r, b; public IntPtr p; } [DllImport(\"shell32.dll\")] public static extern IntPtr SHAppBarMessage(uint m, ref D d); [DllImport(\"user32.dll\", CharSet=CharSet.Unicode)] public static extern IntPtr FindWindow(string c, string n);'; $d = New-Object W.Bar+D; $d.cb = [Runtime.InteropServices.Marshal]::SizeOf($d); $d.h = [W.Bar]::FindWindow('Shell_TrayWnd', [NullString]::Value); $d.p = [IntPtr]%ESTADO%; [void][W.Bar]::SHAppBarMessage(10, [ref]$d)"
exit /b %errorlevel%
