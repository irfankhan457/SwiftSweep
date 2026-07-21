@echo off
setlocal
if "%SWIFTSWEEP_SKIP_APP_BUILD%"=="1" goto :build_installer
call "%~dp0build-release.bat"
if errorlevel 1 exit /b %errorlevel%
:build_installer
set "FRAMEWORK_MSBUILD=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\MSBuild.exe"
set "ROSLYN_DIR=C:\Program Files (x86)\Microsoft Visual Studio\18\BuildTools\MSBuild\Current\Bin\Roslyn"
"%FRAMEWORK_MSBUILD%" "%~dp0Installer\SwiftSweep.Installer.csproj" /t:Rebuild /p:Configuration=Release /p:Platform=AnyCPU "/p:CscToolPath=%ROSLYN_DIR%" /v:minimal
if errorlevel 1 exit /b %errorlevel%
echo Installer built: %~dp0Installer\bin\Release\SwiftSweep-Release-1-Setup.exe
exit /b 0
