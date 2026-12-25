@echo off
setlocal
rem Wrapper portabel: seluruh logika ada di scripts\build_native.ps1
rem (VS/Build Tools ditemukan via vswhere; CMake + Ninja dari VS atau PATH).
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0build_native.ps1" %*
exit /b %errorlevel%
