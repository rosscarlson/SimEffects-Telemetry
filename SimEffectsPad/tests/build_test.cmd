@echo off
rem Builds and runs tests\pad_test.c against out\SimEffectsPad.dll and a real SDL3.dll.
rem Usage: build_test.cmd <folder with SDL3.dll, e.g. VODKA's>
setlocal
set VSWHERE=%ProgramFiles(x86)%\Microsoft Visual Studio\Installer\vswhere.exe
for /f "usebackq delims=" %%i in (`call "%VSWHERE%" -latest -products * -property installationPath`) do set VS=%%i
call "%VS%\VC\Auxiliary\Build\vcvars64.bat" >nul 2>&1 || exit /b 1
cd /d "%~dp0.."
if not exist build mkdir build
cl /nologo /W4 /Fo:build\ /Fe:build\pad_test.exe tests\pad_test.c || exit /b 1
build\pad_test.exe "%~1" out\SimEffectsPad.dll
