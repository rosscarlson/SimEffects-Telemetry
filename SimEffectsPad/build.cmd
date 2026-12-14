@echo off
rem Builds out\SimEffectsPad.dll (the VODKA mod for GTA VI's in-game pad) with the Visual Studio 2022 Build Tools (x64).
rem GtTelemetry.App.csproj runs this and embeds the result.
setlocal
set VSWHERE=%ProgramFiles(x86)%\Microsoft Visual Studio\Installer\vswhere.exe
for /f "usebackq delims=" %%i in (`call "%VSWHERE%" -latest -products * -property installationPath`) do set VS=%%i
call "%VS%\VC\Auxiliary\Build\vcvars64.bat" >nul || exit /b 1
cd /d "%~dp0"
if not exist out mkdir out
if not exist build mkdir build
cl /nologo /O2 /W4 /WX /MT /LD /std:c11 /Fo:build\ /Fe:out\SimEffectsPad.dll src\pad.c /link /IMPLIB:build\SimEffectsPad.lib || exit /b 1
