@echo off
setlocal EnableExtensions
set "ROOT=%~dp0.."
set "VS=C:\Program Files (x86)\Microsoft Visual Studio\2022\BuildTools"
set "CMAKE=%VS%\Common7\IDE\CommonExtensions\Microsoft\CMake\CMake\bin\cmake.exe"
set "NINJA=%VS%\Common7\IDE\CommonExtensions\Microsoft\CMake\Ninja\ninja.exe"
set "VCVARS=%VS%\VC\Auxiliary\Build\vcvars64.bat"

if not exist "%VCVARS%" (
  echo [build_native] vcvars64.bat not found: "%VCVARS%"
  exit /b 1
)
call "%VCVARS%" >nul
if errorlevel 1 exit /b 1

"%CMAKE%" --version | findstr /R "." >nul
"%CMAKE%" -S "%ROOT%\src\native" -B "%ROOT%\artifacts\build\native" -G Ninja ^
  -DCMAKE_BUILD_TYPE=Release ^
  -DCMAKE_MAKE_PROGRAM="%NINJA%" ^
  -DCMAKE_C_COMPILER=cl -DCMAKE_CXX_COMPILER=cl ^
  -DAURORA_BUILD_TESTS=ON
if errorlevel 1 exit /b 1

"%CMAKE%" --build "%ROOT%\artifacts\build\native" --config Release
exit /b %errorlevel%
