@echo off
REM ==========================================================================
REM  LaserRD - Enregistrement du complément SolidWorks (à lancer en ADMINISTRATEUR)
REM  Phoebus du F.L.A.L.
REM ==========================================================================
setlocal
set REGASM=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\RegAsm.exe
set DLL=%~dp0bin\Release\LaserRD.dll
if not exist "%DLL%" set DLL=%~dp0LaserRD.dll
if not exist "%DLL%" (
  echo LaserRD.dll introuvable. Compilez d'abord le projet en Release x64.
  pause & exit /b 1
)
tasklist /FI "IMAGENAME eq SLDWORKS.exe" 2>nul | find /I "SLDWORKS.exe" >nul && (echo SolidWorks est ouvert : fermez-le, puis REGENEREZ la solution avant d'installer. & pause & exit /b 1)
for %%F in ("%DLL%") do echo DLL utilisee : %%~fF  (generee le %%~tF)
net session >nul 2>&1 || (echo Ce script doit etre lance en tant qu'administrateur. & pause & exit /b 1)
REM Debloque les fichiers venant d'un ZIP telecharge
powershell -NoProfile -Command "Get-ChildItem -Path '%~dp0' -Recurse | Unblock-File" >nul 2>&1
"%REGASM%" /codebase "%DLL%"
if errorlevel 1 (echo Echec de l'enregistrement. & pause & exit /b 1)
echo.
echo Complement enregistre. Relancez SolidWorks : menu Outils ^> Laser RD, ou onglet "Laser RD".
pause
