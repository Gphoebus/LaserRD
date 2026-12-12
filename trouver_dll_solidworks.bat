@echo off
REM Cherche les DLL d'interop SolidWorks LES PLUS RECENTES (dossier api\redist de preference)
REM et copie les 3 DLL dans lib\ - Phoebus du F.L.A.L.
echo Recherche des DLL SolidWorks (peut prendre une minute)...
powershell -NoProfile -ExecutionPolicy Bypass -Command ^
 "$roots = @('C:\Program Files\SOLIDWORKS Corp','D:\Program Files\SOLIDWORKS Corp','C:\Program Files','D:\Program Files') | Where-Object { Test-Path $_ } | Select-Object -First 2;" ^
 "$names = 'sldworks','swconst','swpublished';" ^
 "$all = Get-ChildItem -Path $roots -Filter 'SolidWorks.Interop.sldworks.dll' -Recurse -ErrorAction SilentlyContinue | Where-Object { $d = $_.DirectoryName; @($names | Where-Object { -not (Test-Path (Join-Path $d ('SolidWorks.Interop.' + $_ + '.dll'))) }).Count -eq 0 };" ^
 "if (-not $all) { Write-Host 'Aucun dossier ne contient les 3 DLL. Copiez-les a la main depuis ...\SOLIDWORKS\api\redist vers lib.'; exit 1 }" ^
 "Write-Host 'Dossiers contenant les 3 DLL :'; $all | ForEach-Object { Write-Host ('  ' + [Reflection.AssemblyName]::GetAssemblyName($_.FullName).Version + '  ' + $_.DirectoryName) };" ^
 "$f = $all | Sort-Object @{Expression={ [Reflection.AssemblyName]::GetAssemblyName($_.FullName).Version }; Descending=$true}, @{Expression={ $_.DirectoryName -like '*\api\redist' }; Descending=$true} | Select-Object -First 1;" ^
 "Write-Host ('Retenu : ' + $f.DirectoryName);" ^
 "New-Item -ItemType Directory -Force -Path '%~dp0lib' | Out-Null;" ^
 "foreach ($n in $names) { Copy-Item (Join-Path $f.DirectoryName ('SolidWorks.Interop.' + $n + '.dll')) '%~dp0lib' -Force }" ^
 "Write-Host 'Les 3 DLL sont copiees dans lib. Visual Studio : Regenerer la solution (Release x64), puis installer.bat en administrateur.'"
pause
