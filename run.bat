@echo off
setlocal

where dotnet >nul 2>&1
if errorlevel 1 (
    echo Error: .NET SDK ^(dotnet^) was not found in PATH.
    echo Please install the .NET 10 SDK and try again.
    exit /b 1
)

echo Starting SaaSFEA local dev server ^(building if needed^)...
dotnet run --project "%~dp0src\SaaSFEA.Web\SaaSFEA.Web.csproj" %*
