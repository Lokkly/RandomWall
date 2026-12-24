@echo off
setlocal
cd /d "%~dp0"
call build.cmd /p:TestBuild=true
if errorlevel 1 exit /b 1
".build\tests\RandomWall.Tests.exe"
exit /b %errorlevel%
