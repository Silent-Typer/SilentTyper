@echo off
cd /d "%~dp0"
dotnet publish SilentTyper.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -o build
if errorlevel 1 exit /b 1
echo Built: build\SilentTyper.exe
pause
