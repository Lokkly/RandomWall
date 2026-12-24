@echo off
setlocal
cd /d "%~dp0"
set "platform=x64"
set "fx=%SystemRoot%\Microsoft.NET\Framework64\v4.0.30319"
if not exist "%fx%\MSBuild.exe" (
  set "platform=x86"
  set "fx=%SystemRoot%\Microsoft.NET\Framework\v4.0.30319"
)
"%fx%\MSBuild.exe" RandomWall.csproj /nologo /v:minimal /p:UseRuntimeAssemblies=true /p:PlatformTarget=%platform% %*
exit /b %errorlevel%
