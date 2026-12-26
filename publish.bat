@echo off
rem ============================================================================
rem  Builds the release bundle:
rem      Publish\v<version>\
rem          N_m3u8DL_RE_GUI_v<version>\
rem          N_m3u8DL_RE_GUI_v<version>.zip
rem          nre-stream-bridge-v<ext_version>-firefox.zip
rem          nre-stream-bridge-v<ext_version>-chrome.zip
rem          SHA256SUMS.txt
rem
rem  The version is AppVersion in Directory.Build.props, the only place a version
rem  is typed. There is no version argument on purpose: a literal here is one more
rem  copy that goes stale. After publishing, the exe's FileVersion is checked
rem  against it.
rem
rem  Everything is assembled in Publish\.staging\v<version> and moved into place
rem  only after every check passes, so a failed run never leaves a half-built release.
rem
rem  Usage:  publish.bat            (opens Explorer and pauses at the end)
rem          publish.bat /nopause   (for use from another script)
rem ============================================================================
setlocal EnableExtensions

set "NOPAUSE="
if /i "%~1"=="/nopause" set "NOPAUSE=1"

set "ROOT=%~dp0"
set "PROJECT=%ROOT%N_m3u8DL_RE_GUI\N_m3u8DL_RE_GUI.csproj"
set "OUT_ROOT=%ROOT%Publish"
set "STAGE=%OUT_ROOT%\.staging"

echo ========================================================
echo   N_m3u8DL_RE_GUI release packager
echo ========================================================

rem --- 1. Versions: read from the project and extension, never typed here -----
set "VERSION="
for /f "usebackq delims=" %%v in (`dotnet msbuild "%PROJECT%" -getProperty:AppVersion -nologo`) do set "VERSION=%%v"
if not defined VERSION set "MSG=Could not read AppVersion from Directory.Build.props." & goto :fail
echo %VERSION%|findstr /r /x "[0-9][0-9]*\.[0-9][0-9]*\.[0-9][0-9]*" >nul
if errorlevel 1 set "MSG=AppVersion '%VERSION%' is not a plain major.minor.patch version." & goto :fail

set "EXT_VERSION="
for /f "usebackq delims=" %%e in (`powershell -NoProfile -Command "(Get-Content -Raw '%ROOT%extension\manifest.json' | ConvertFrom-Json).version"`) do set "EXT_VERSION=%%e"
if not defined EXT_VERSION set "MSG=Could not read version from extension\manifest.json." & goto :fail

set "BUNDLE=v%VERSION%"
set "NAME=N_m3u8DL_RE_GUI_%BUNDLE%"

set "FINAL_DIR=%OUT_ROOT%\%BUNDLE%"
set "FINAL_APP=%FINAL_DIR%\%NAME%"
set "FINAL_ZIP=%FINAL_DIR%\%NAME%.zip"
set "FINAL_FX_ZIP=%FINAL_DIR%\nre-stream-bridge-v%EXT_VERSION%-firefox.zip"
set "FINAL_CHROME_ZIP=%FINAL_DIR%\nre-stream-bridge-v%EXT_VERSION%-chrome.zip"
set "FINAL_SHA=%FINAL_DIR%\SHA256SUMS.txt"

set "DIST_DIR=%STAGE%\%BUNDLE%"
set "DIST_APP=%DIST_DIR%\%NAME%"
set "DIST_ZIP=%DIST_DIR%\%NAME%.zip"
set "DIST_FX_ZIP=%DIST_DIR%\nre-stream-bridge-v%EXT_VERSION%-firefox.zip"
set "DIST_CHROME_ZIP=%DIST_DIR%\nre-stream-bridge-v%EXT_VERSION%-chrome.zip"
set "DIST_SHA=%DIST_DIR%\SHA256SUMS.txt"

echo App Version       : %VERSION%
echo Extension Version : %EXT_VERSION%
echo Release Output    : %FINAL_DIR%
echo.

rem --- 2. Prerequisites: fail before spending minutes on a build --------------
for %%f in ("N_m3u8DL-RE.exe" "ffmpeg.exe" "m3u8_cf_bypass.py" "python-runtime.ps1" "extension\manifest.json") do if not exist "%ROOT%%%~f" set "MSG=%%~f is missing from the project root. Nothing was built." & goto :fail
where node >nul 2>&1
if errorlevel 1 set "MSG=Node.js is not on PATH. It derives the Firefox extension from extension\manifest.json. Nothing was built." & goto :fail

rem --- 3. Fresh staging folder ------------------------------------------------
call :rmstage
if exist "%STAGE%" set "MSG=Could not clear %STAGE%." & goto :fail
mkdir "%DIST_APP%"
if errorlevel 1 set "MSG=Could not create %DIST_APP%." & goto :fail

rem --- 4. Publish the app (single file, self-contained, no debug symbols) -----
echo Publishing...
dotnet publish "%PROJECT%" -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true -p:DebugType=none -p:DebugSymbols=false -o "%DIST_APP%"
if errorlevel 1 set "MSG=dotnet publish failed." & goto :fail

rem --- 5. Companions the app needs next to it ---------------------------------
echo.
echo Copying engine, ffmpeg, Cloudflare script and browser extension...
for %%f in ("N_m3u8DL-RE.exe" "ffmpeg.exe" "m3u8_cf_bypass.py") do (
    copy /y "%ROOT%%%~f" "%DIST_APP%\" >nul
    if errorlevel 1 set "MSG=Could not copy %%~f." & goto :fail
)
rem Python with curl_cffi for the Cloudflare script. Downloaded once (python.org, PyPI), then taken from tools\python-runtime.
powershell -NoProfile -ExecutionPolicy Bypass -File "%ROOT%python-runtime.ps1" "%DIST_APP%\python"
if errorlevel 1 set "MSG=Could not build the bundled Python." & goto :fail
rem The extension without its tests, package.json, node_modules and design-tool caches (.impeccable). robocopy exits 0-7 on success.
robocopy "%ROOT%extension" "%DIST_APP%\extension-chrome" /E /XD "%ROOT%extension\test" "%ROOT%extension\node_modules" "%ROOT%extension\scripts" "%ROOT%extension\dist-firefox" "%ROOT%extension\.impeccable" /XF package.json /NFL /NDL /NJH /NJS /NP >nul
if errorlevel 8 set "MSG=Could not copy the extension folder." & goto :fail
rem Firefox cannot run the Chrome manifest (service_worker), so ship a second folder derived from it. Same source files, one different manifest.json.
node "%ROOT%extension\scripts\firefox-manifest.mjs"
if errorlevel 1 set "MSG=Could not build the Firefox extension." & goto :fail
robocopy "%ROOT%extension\dist-firefox" "%DIST_APP%\extension-firefox" /E /NFL /NDL /NJH /NJS /NP >nul
if errorlevel 8 set "MSG=Could not copy the Firefox extension folder." & goto :fail

rem --- 6. Verify what is about to ship ----------------------------------------
call :verify "%DIST_APP%"
if errorlevel 1 goto :fail

set "EXE_VERSION="
for /f "usebackq delims=" %%v in (`powershell -NoProfile -Command "(Get-Item -LiteralPath (Join-Path $env:DIST_APP 'N_m3u8DL_RE_GUI.exe')).VersionInfo.FileVersion"`) do set "EXE_VERSION=%%v"
if not "%EXE_VERSION%"=="%VERSION%.0" set "MSG=The exe reports version '%EXE_VERSION%' but AppVersion is %VERSION%." & goto :fail
findstr /c:"\"%VERSION%\"" "%DIST_APP%\extension-chrome\suite-version.json" >nul
if errorlevel 1 set "MSG=extension-chrome\suite-version.json does not name version %VERSION%." & goto :fail

rem --- 7. Zips with forward-slash names and root manifests ---------------------
rem System32 tar (bsdtar, built into Windows 10+; not Git's GNU tar, which cannot write zip) writes spec-correct '/' names.
echo Creating %NAME%.zip...
"%SystemRoot%\System32\tar.exe" -a -c -f "%DIST_ZIP%" -C "%DIST_DIR%" "%NAME%"
if errorlevel 1 set "MSG=Could not create the main zip with tar." & goto :fail
powershell -NoProfile -Command "Add-Type -AssemblyName System.IO.Compression.FileSystem; $z = [System.IO.Compression.ZipFile]::OpenRead($env:DIST_ZIP); try { $bad = @($z.Entries | Where-Object { $_.FullName -like '*\*' -or -not $_.FullName.StartsWith($env:NAME + '/') }); if ($bad.Count) { exit 1 } else { exit 0 } } finally { $z.Dispose() }"
if errorlevel 1 set "MSG=The main zip has entries outside %NAME%/ or with backslashes." & goto :fail

echo Creating nre-stream-bridge-v%EXT_VERSION%-firefox.zip...
"%SystemRoot%\System32\tar.exe" -a -c -f "%DIST_FX_ZIP%" -C "%DIST_APP%\extension-firefox" *
if errorlevel 1 set "MSG=Could not create the Firefox extension zip." & goto :fail
powershell -NoProfile -Command "Add-Type -AssemblyName System.IO.Compression.FileSystem; $z = [System.IO.Compression.ZipFile]::OpenRead($env:DIST_FX_ZIP); try { $bad = @($z.Entries | Where-Object { $_.FullName -like '*\*' }); $hasM = @($z.Entries | Where-Object { $_.FullName -eq 'manifest.json' }); if ($bad.Count -or -not $hasM.Count) { exit 1 } else { exit 0 } } finally { $z.Dispose() }"
if errorlevel 1 set "MSG=Firefox extension zip has backslashes or is missing root manifest.json." & goto :fail

echo Creating nre-stream-bridge-v%EXT_VERSION%-chrome.zip...
"%SystemRoot%\System32\tar.exe" -a -c -f "%DIST_CHROME_ZIP%" -C "%DIST_APP%\extension-chrome" *
if errorlevel 1 set "MSG=Could not create the Chrome extension zip." & goto :fail
powershell -NoProfile -Command "Add-Type -AssemblyName System.IO.Compression.FileSystem; $z = [System.IO.Compression.ZipFile]::OpenRead($env:DIST_CHROME_ZIP); try { $bad = @($z.Entries | Where-Object { $_.FullName -like '*\*' }); $hasM = @($z.Entries | Where-Object { $_.FullName -eq 'manifest.json' }); if ($bad.Count -or -not $hasM.Count) { exit 1 } else { exit 0 } } finally { $z.Dispose() }"
if errorlevel 1 set "MSG=Chrome extension zip has backslashes or is missing root manifest.json." & goto :fail

echo Generating SHA256SUMS.txt...
rem The app refuses an update whose zip has no line here, so this must never be short.
rem .NET, not Get-FileHash: started from PowerShell 7, Windows PowerShell inherits a module path without it.
rem LF line endings: Set-Content writes CRLF, and `sha256sum -c` then looks for file names ending in a carriage return.
powershell -NoProfile -Command "$ErrorActionPreference = 'Stop'; $sha = [Security.Cryptography.SHA256]::Create(); $l = foreach ($f in [IO.Directory]::GetFiles($env:DIST_DIR, '*.zip') | Sort-Object) { $s = [IO.File]::OpenRead($f); try { [BitConverter]::ToString($sha.ComputeHash($s)).Replace('-', '').ToLower() + '  ' + [IO.Path]::GetFileName($f) } finally { $s.Dispose() } }; [IO.File]::WriteAllText($env:DIST_SHA, ($l -join [char]10) + [char]10)"
if errorlevel 1 set "MSG=Could not generate SHA256SUMS.txt." & goto :fail
for %%f in ("%DIST_ZIP%" "%DIST_FX_ZIP%" "%DIST_CHROME_ZIP%") do (
    findstr /r /c:"^[0-9a-f][0-9a-f]*  %%~nxf" "%DIST_SHA%" >nul 2>&1
    if errorlevel 1 set "MSG=SHA256SUMS.txt has no checksum for %%~nxf." & goto :fail
)

rem --- 8. Everything passed: swap it in. The previous release bundle is renamed
rem     aside first and put back if anything fails.
if exist "%FINAL_DIR%.old" rd /s /q "%FINAL_DIR%.old"
if exist "%FINAL_DIR%.old" set "MSG=Could not clear the leftover %FINAL_DIR%.old." & goto :fail
if exist "%FINAL_DIR%" (
    for %%i in (1 2 3 4 5) do if exist "%FINAL_DIR%" (
        ren "%FINAL_DIR%" "%BUNDLE%.old" 2>nul
        if exist "%FINAL_DIR%" ping -n 2 127.0.0.1 >nul
    )
)
if exist "%FINAL_DIR%" set "MSG=Could not set aside the previous release bundle. Is it open in Explorer or a terminal?" & goto :fail

rem From here the previous release is aside, so a failure must put it back. Earlier failures leave it untouched.
set "SWAPPING=1"
move "%DIST_DIR%" "%FINAL_DIR%" >nul
if errorlevel 1 set "MSG=Could not move the release bundle into place." & goto :fail
call :verify "%FINAL_APP%"
if errorlevel 1 goto :fail
for %%f in ("%FINAL_ZIP%" "%FINAL_FX_ZIP%" "%FINAL_CHROME_ZIP%" "%FINAL_SHA%") do if not exist "%%~f" set "MSG=Missing %%~nxf in final release." & goto :fail

rem The swap held: the previous release is no longer needed.
if exist "%FINAL_DIR%.old" rd /s /q "%FINAL_DIR%.old"
set "SWAPPING="
call :rmstage

echo.
echo ========================================================
echo   Success: Release %BUNDLE%
echo   Directory        : %FINAL_DIR%
echo   App Folder       : %FINAL_APP%
echo   Zip (Main)       : %FINAL_ZIP%
echo   Zip (Firefox AMO): %FINAL_FX_ZIP%
echo   Zip (Chrome)     : %FINAL_CHROME_ZIP%
echo   Checksums        : %FINAL_SHA%
echo ========================================================
if not defined NOPAUSE explorer "%FINAL_DIR%"
if not defined NOPAUSE pause
exit /b 0

:fail
echo.
echo [ERROR] %MSG%
if defined SWAPPING call :rollback
call :rmstage
if not defined NOPAUSE pause
exit /b 1

rem Removes the staging folder, retrying: a just-written exe can be briefly locked by a scanner.
:rmstage
for %%i in (1 2 3 4 5) do if exist "%STAGE%" (
    rd /s /q "%STAGE%" 2>nul
    if exist "%STAGE%" ping -n 3 127.0.0.1 >nul
)
exit /b 0

rem Puts the previous release back after a failed swap, discarding whatever half arrived.
:rollback
if exist "%FINAL_DIR%.old" (
    if exist "%FINAL_DIR%" rd /s /q "%FINAL_DIR%"
    if not exist "%FINAL_DIR%" ren "%FINAL_DIR%.old" "%BUNDLE%"
)
echo The previous release was left in place.
exit /b 0

rem Checks that a release folder holds exactly what should ship. Sets MSG and returns 1 if not.
:verify
for %%f in (N_m3u8DL_RE_GUI.exe N_m3u8DL-RE.exe ffmpeg.exe m3u8_cf_bypass.py python\python.exe python\LICENSE.txt python\Lib\site-packages\curl_cffi\__init__.py extension-chrome\manifest.json extension-chrome\suite-version.json extension-firefox\manifest.json) do if not exist "%~1\%%f" set "MSG=The release folder is missing %%f." & exit /b 1
for %%f in (config.json config.txt extension-chrome\test extension-chrome\package.json extension-chrome\node_modules extension-chrome\.impeccable extension-firefox\.impeccable extension-firefox\test extension-firefox\package.json) do if exist "%~1\%%f" set "MSG=The release folder must not contain %%f." & exit /b 1
findstr /c:"service_worker" "%~1\extension-chrome\manifest.json" >nul 2>&1
if errorlevel 1 set "MSG=extension-chrome\manifest.json is missing a Chrome service_worker." & exit /b 1
findstr /c:"service_worker" "%~1\extension-firefox\manifest.json" >nul 2>&1
if not errorlevel 1 set "MSG=extension-firefox\manifest.json still has a Chrome service_worker." & exit /b 1
if exist "%~1\*.pdb" set "MSG=The release folder contains debug symbols." & exit /b 1
exit /b 0
