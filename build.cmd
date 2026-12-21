@echo off
setlocal
pushd "%~dp0"
if not defined ISCC set "ISCC=%CD%\tools\Inno\ISCC.exe"
if not exist "%ISCC%" (
  echo Set ISCC to the full path of the Inno Setup compiler.
  goto error
)
set "feed=-p:RestoreSources=https://api.nuget.org/v3/index.json"
if /I "%~1"=="offline" set "feed="
dotnet restore src\Blackout.csproj -r win-x64 -p:SelfContained=true --packages tools\packages --nologo %feed%
if errorlevel 1 goto error
dotnet build src\Blackout.csproj -c Release -r win-x64 --no-self-contained --no-restore -p:WithTests=true -o qa --nologo
if errorlevel 1 goto error
dotnet publish src\Blackout.csproj -c Release -r win-x64 --self-contained true --no-restore -p:WithTests=false -o out\publish --nologo
if errorlevel 1 goto error
"%ISCC%" /Q Blackout.iss
if errorlevel 1 goto error
echo Built %CD%\out\Blackout-Setup.exe
popd
exit /b 0
:error
popd
exit /b 1
