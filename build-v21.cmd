@echo off
setlocal

where dotnet >nul 2>nul
if errorlevel 1 (
  echo ERROR: .NET SDK was not found. Install the .NET 8 SDK or Visual Studio 2022 with .NET desktop development. 1>&2
  exit /b 1
)

dotnet --list-sdks | findstr /r "^[8-9]\." >nul
if errorlevel 1 (
  echo ERROR: A modern .NET SDK was not found. The legacy .NET Framework MSBuild cannot build this SDK-style solution. 1>&2
  exit /b 1
)

if not defined TiaPortalLocation set "TiaPortalLocation=C:\Program Files\Siemens\Automation\Portal V21"
set "TIA_V21_API=%TiaPortalLocation%\PublicAPI\V21\net48"
for %%D in (Base Step7 Safety WinCC WinCC.Extension WinCCUnified) do (
  if not exist "%TIA_V21_API%\Siemens.Engineering.%%D.dll" (
    echo ERROR: Required TIA Portal Openness V21 module Siemens.Engineering.%%D.dll was not found in "%TIA_V21_API%". 1>&2
    echo Install the required TIA Portal V21 Openness, STEP 7, Safety, WinCC and WinCC Unified components or correct TiaPortalLocation. 1>&2
    exit /b 1
  )
)

echo Restoring packages...
dotnet restore "src\TiaMcpServer\TiaMcpServer.csproj"
if errorlevel 1 exit /b %errorlevel%
dotnet restore "src\TiaMcpLauncherV21\TiaMcpLauncherV21.csproj"
if errorlevel 1 exit /b %errorlevel%

echo Building TiaMcpServer for TIA Portal V21...
dotnet build "src\TiaMcpServer\TiaMcpServer.csproj" --configuration Release --no-restore
if errorlevel 1 exit /b %errorlevel%

echo Building the stable TIA Portal V21 launcher...
dotnet build "src\TiaMcpLauncherV21\TiaMcpLauncherV21.csproj" --configuration Release --no-restore
if errorlevel 1 exit /b %errorlevel%

echo Build completed. Output: src\TiaMcpServer\bin\Release\net48
endlocal

