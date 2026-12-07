@echo off
setlocal
set "ROOT=%~dp0"
if "%ROOT:~-1%"=="\" set "ROOT=%ROOT:~0,-1%"

if exist "%ROOT%\src\.buildhome\appdata\NuGet\NuGet.Config" (
    set "DOTNET_CLI_HOME=%ROOT%\src\.buildhome"
    set "APPDATA=%ROOT%\src\.buildhome\appdata"
    set "LOCALAPPDATA=%ROOT%\src\.buildhome\localappdata"
)
set "DOTNET_SKIP_FIRST_TIME_EXPERIENCE=1"
set "DOTNET_NOLOGO=1"

echo [1/4] Building Novelsoul...
dotnet build "%ROOT%\src\Novelsoul\Novelsoul.csproj" -c Release
if errorlevel 1 exit /b %errorlevel%

echo [2/4] Building NovelsoulChecks & NovelsoulWindowChecks...
dotnet build "%ROOT%\src\NovelsoulChecks\NovelsoulChecks.csproj" -c Release
if errorlevel 1 exit /b %errorlevel%
dotnet build "%ROOT%\src\NovelsoulWindowChecks\NovelsoulWindowChecks.csproj" -c Release
if errorlevel 1 exit /b %errorlevel%

echo [3/4] Running NovelsoulChecks...
"%ROOT%\src\NovelsoulChecks\bin\Release\net10.0\NovelsoulChecks.exe"
if errorlevel 1 exit /b %errorlevel%

echo [3.5/4] Ensuring Three Kingdoms ZH/JA showcase books exist in Novelsoul-Workspace\Books...
"%ROOT%\src\NovelsoulChecks\bin\Release\net10.0\NovelsoulChecks.exe" --seed-shelf "%ROOT%\Novelsoul-Workspace\Books"
if errorlevel 1 exit /b %errorlevel%

echo [4/4] Publishing to App\...
dotnet publish "%ROOT%\src\Novelsoul\Novelsoul.csproj" -c Release --no-restore -o "%ROOT%\App"
if errorlevel 1 exit /b %errorlevel%

echo Done! Latest app is ready at: %ROOT%\App\Novelsoul.exe
