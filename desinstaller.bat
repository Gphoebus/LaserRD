@echo off
REM LaserRD - Désinscription du complément (ADMINISTRATEUR) - Phoebus du F.L.A.L.
set REGASM=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\RegAsm.exe
set DLL=%~dp0bin\Release\LaserRD.dll
if not exist "%DLL%" set DLL=%~dp0LaserRD.dll
"%REGASM%" /u "%DLL%"
pause
