@echo off
cd /d "%~dp0"
echo Building Nexora. The first run downloads large .NET packages.
dotnet publish Nexora.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -o out -tl:off -v:normal
if errorlevel 1 (echo BUILD FAILED & pause & exit /b 1)
copy /y Assets\app.ico out\app.ico
echo DONE: out\Nexora.exe
pause
