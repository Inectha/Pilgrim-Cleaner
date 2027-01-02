@echo off
if defined DOTNET_ROOT if exist "%DOTNET_ROOT%\dotnet.exe" (
    "%DOTNET_ROOT%\dotnet.exe" %*
    exit /b %ERRORLEVEL%
)
for /f "delims=" %%I in ('where dotnet.exe 2^>nul') do (
    "%%I" %*
    exit /b %ERRORLEVEL%
)
if exist "%ProgramFiles%\dotnet\dotnet.exe" (
    "%ProgramFiles%\dotnet\dotnet.exe" %*
    exit /b %ERRORLEVEL%
)
if exist "%LOCALAPPDATA%\Microsoft\dotnet\dotnet.exe" (
    "%LOCALAPPDATA%\Microsoft\dotnet\dotnet.exe" %*
    exit /b %ERRORLEVEL%
)
echo [.NET Not Found] Please install the .NET 10 SDK from https://dotnet.microsoft.com/download/dotnet/10.0
exit /b 1
