@echo off
setlocal
set "ROOT=%~dp0"
if "%ROOT:~-1%"=="\" set "ROOT=%ROOT:~0,-1%"

set "DOTNET_SKIP_FIRST_TIME_EXPERIENCE=1"
set "DOTNET_NOLOGO=1"

echo [1/4] Building and running NovelsoulChecks...
dotnet build "%ROOT%\src\NovelsoulChecks\NovelsoulChecks.csproj" -c Release
if errorlevel 1 exit /b %errorlevel%
"%ROOT%\src\NovelsoulChecks\bin\Release\net10.0\NovelsoulChecks.exe"
if errorlevel 1 exit /b %errorlevel%

echo [2/4] Publishing self-contained single-file portable package (win-x64)...
if exist "%ROOT%\dist\portable" rmdir /s /q "%ROOT%\dist\portable"
mkdir "%ROOT%\dist\portable\Books"
dotnet publish "%ROOT%\src\Novelsoul\Novelsoul.csproj" -c Release -r win-x64 --self-contained true ^
  -p:PublishSingleFile=true ^
  -p:IncludeNativeLibrariesForSelfExtract=true ^
  -p:EnableCompressionInSingleFile=true ^
  -p:DebugType=none -p:DebugSymbols=false ^
  -o "%ROOT%\dist\portable"
if errorlevel 1 exit /b %errorlevel%

echo [3/4] Seeding bilingual Romance of the Three Kingdoms showcase books...
"%ROOT%\src\NovelsoulChecks\bin\Release\net10.0\NovelsoulChecks.exe" --seed-shelf "%ROOT%\dist\portable\Books"
if errorlevel 1 exit /b %errorlevel%
if exist "%ROOT%\Skills" xcopy "%ROOT%\Skills" "%ROOT%\dist\portable\Skills\" /E /I /Y >nul
if exist "%ROOT%\LICENSE" copy /y "%ROOT%\LICENSE" "%ROOT%\dist\portable\LICENSE" >nul
echo Portable mode enabled. Delete this file to store books in %%LOCALAPPDATA%%\Novelsoul\Books.> "%ROOT%\dist\portable\portable.mode"
copy /y "%ROOT%\docs\PORTABLE-QUICKSTART.txt" "%ROOT%\dist\portable\QUICKSTART.txt" >nul
(
  echo @echo off
  echo start "" "%%~dp0Novelsoul.exe" --data "%%~dp0Books"
) > "%ROOT%\dist\portable\Start-Portable.cmd"

echo [4/4] Compressing dist\Novelsoul-win-x64-portable.zip...
powershell -NoProfile -Command "Compress-Archive -Path '%ROOT%\dist\portable\*' -DestinationPath '%ROOT%\dist\Novelsoul-win-x64-portable.zip' -Force"
if errorlevel 1 exit /b %errorlevel%

echo Done! Portable package is ready at: %ROOT%\dist\Novelsoul-win-x64-portable.zip
