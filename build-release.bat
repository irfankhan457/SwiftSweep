@echo off
setlocal
set "PROJECT_DIR=%~dp0"
set "FRAMEWORK_MSBUILD=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\MSBuild.exe"
set "ROSLYN_DIR=C:\Program Files (x86)\Microsoft Visual Studio\18\BuildTools\MSBuild\Current\Bin\Roslyn"

if not exist "%FRAMEWORK_MSBUILD%" goto :missing_msbuild
if not exist "%ROSLYN_DIR%\csc.exe" goto :missing_roslyn

"%FRAMEWORK_MSBUILD%" "%PROJECT_DIR%SwiftSweep.csproj" /t:Rebuild /p:Configuration=Release /p:Platform=AnyCPU "/p:CscToolPath=%ROSLYN_DIR%" /v:minimal
if errorlevel 1 exit /b %errorlevel%

echo.
echo Build complete: %PROJECT_DIR%bin\Release\SwiftSweep.exe
exit /b 0

:missing_msbuild
echo MSBuild was not found.
exit /b 1

:missing_roslyn
echo Roslyn compiler was not found.
exit /b 1
