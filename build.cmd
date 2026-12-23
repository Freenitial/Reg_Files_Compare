@echo off
rem Builds build\Reg_Files_Compare.exe (Native AOT, one file) and runs the unit tests.
rem Needs the .NET 11 SDK and Visual Studio 2022 or later (or its Build Tools) with the
rem "Desktop development with C++" workload, whose linker Native AOT uses (BUILD.md). Run it from a plain
rem terminal: the Developer PowerShell garbles the accented profile path and dotnet then fails.
setlocal EnableExtensions

set "ROOT=%~dp0"
set "OUT=%ROOT%build"
set "EXE_NAME=Reg_Files_Compare.exe"
set "PUBLISH=%OUT%\publish"
set "EXE=%PUBLISH%\%EXE_NAME%"

rem The exe is published in build\publish\ and moved to build\ once every check and test passed:
rem sign.cmd signs build\Reg_Files_Compare.exe, so a failed or older build must not stay there.
del /q "%OUT%\%EXE_NAME%" >nul 2>&1
if exist "%OUT%\%EXE_NAME%" (
    echo "%OUT%\%EXE_NAME%" cannot be replaced: close it first.
    exit /b 1
)

where dotnet >nul 2>&1 || (
    echo dotnet not found: install the .NET 11 SDK.
    exit /b 1
)

rem The unit tests first: a build whose tests fail is not published.
dotnet test "%ROOT%Tests\RegCompare.Tests.csproj" --nologo || exit /b 1

rem Native AOT, one file (RegCompare.csproj).
if exist "%PUBLISH%" rmdir /s /q "%PUBLISH%"
dotnet publish "%ROOT%RegCompare.csproj" -c Release -r win-x64 -o "%PUBLISH%" --nologo || exit /b 1
if not exist "%EXE%" (
    echo The publish made no "%EXE_NAME%".
    exit /b 1
)
rem One file: nothing may be left beside the exe (the publish strips the libraries linked into it), or
rem the exe would not run on its own.
dir /b "%PUBLISH%\*.dll" >nul 2>&1 && (
    echo The publish left libraries beside "%EXE_NAME%":
    dir /b "%PUBLISH%\*.dll"
    exit /b 1
)

rem It must start: what Native AOT dropped by mistake, or XAML left uncompiled, only shows then. Its window is
rem closed as soon as it has opened.
powershell -NoProfile -Command "$app = Start-Process -FilePath $env:EXE -PassThru; for ($i = 0; $i -lt 150 -and -not $app.HasExited -and $app.MainWindowHandle -eq 0; $i++) { Start-Sleep -Milliseconds 100; $app.Refresh() }; $opened = -not $app.HasExited -and $app.MainWindowHandle -ne 0; if (-not $app.HasExited) { [void]$app.CloseMainWindow(); if (-not $app.WaitForExit(5000)) { $app.Kill() } }; if (-not $opened) { exit 1 }" || (
    echo "%EXE_NAME%" does not start: its window did not open.
    exit /b 1
)

move /y "%EXE%" "%OUT%\%EXE_NAME%" >nul || exit /b 1
rmdir /s /q "%PUBLISH%" >nul 2>&1
echo.
echo Built "%OUT%\%EXE_NAME%"
exit /b 0
