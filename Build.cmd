@echo off
setlocal
cd /d "%~dp0"
if not exist build mkdir build || exit /b 1
cd build || exit /b 1
set "CSC=%SystemRoot%\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
set "FILES=..\Tool.cs ..\Integrations.cs ..\Connections.cs ..\WinTool.Core\*.cs ..\WinTool.UI\*.cs ..\Updates.cs ..\Removal.cs ..\CalculatorRuntime.cs ..\Launcher.cs ..\Quality.cs ..\Utilities.cs ..\ShellLayout.cs"
set "COMPILER_FLAGS=/nologo /resource:..\assets\stalcraft.json,StalcraftData"
set "COMPILER_FLAGS=%COMPILER_FLAGS% /codepage:65001"
set "COMPILER_FLAGS=%COMPILER_FLAGS% /win32manifest:..\WinTool.manifest"
set "COMPILER_FLAGS=%COMPILER_FLAGS% /optimize+"
set "COMPILER_FLAGS=%COMPILER_FLAGS% /r:Accessibility.dll,System.Web.Extensions.dll"
set "COMPILER_FLAGS=%COMPILER_FLAGS% /lib:%SystemRoot%\Microsoft.NET\Framework64\v4.0.30319\WPF"
set "COMPILER_FLAGS=%COMPILER_FLAGS% /r:UIAutomationClient.dll,UIAutomationTypes.dll,WindowsBase.dll,System.ServiceProcess.dll,System.Security.dll,PresentationCore.dll"
set "COMPILER_FLAGS=%COMPILER_FLAGS% /lib:%SystemRoot%\System32\WinMetadata"
set "COMPILER_FLAGS=%COMPILER_FLAGS% /r:System.Runtime.dll,System.Runtime.InteropServices.WindowsRuntime.dll,Windows.Media.winmd,Windows.Foundation.winmd,Windows.Storage.winmd,Windows.System.winmd,Windows.ApplicationModel.winmd"
set "RESOURCES=/resource:..\banner.bin,WinTool.Banner /resource:..\PresentMon\PresentMon-2.6.1-x64.exe,WinTool.Counter /resource:..\PresentMon\LICENSE.txt,WinTool.License /resource:..\PresentMon\THIRD_PARTY.txt,WinTool.Notices"
set "RESOURCES=%RESOURCES% /resource:..\assets\games\Tarkov.png,WinTool.Tarkov /resource:..\assets\games\Stalcraft.png,WinTool.Stalcraft"
set "COMPILER_FLAGS=%COMPILER_FLAGS% /r:..\assets\WebView2\Microsoft.Web.WebView2.Core.dll /r:..\assets\WebView2\Microsoft.Web.WebView2.WinForms.dll"
for %%W in (Microsoft.Web.WebView2.Core.dll Microsoft.Web.WebView2.WinForms.dll win-x86-WebView2Loader.dll win-x64-WebView2Loader.dll win-arm64-WebView2Loader.dll LICENSE.txt NOTICE.txt) do call set "RESOURCES=%%RESOURCES%% /resource:..\assets\WebView2\%%W,AIW.Web.%%W"
if /I "%~1"=="core" goto unit
if /I "%~1"=="test" goto smoke
"%CSC%" /nologo /codepage:65001 /out:Mallet.exe ..\Mallet.cs || exit /b 1
Mallet.exe WinTool.ico || exit /b 1
"%CSC%" %COMPILER_FLAGS% /target:winexe /win32icon:WinTool.ico %RESOURCES% /out:WinTool.exe %FILES% || exit /b 1
call :sign WinTool.exe || exit /b 1
makecab.exe /D CompressionType=MSZIP WinTool.exe island.cab >nul || exit /b 1
cscript.exe //nologo ..\ToolPackage.vbs || exit /b 1
call :sign WinTool.msi || exit /b 1
cscript.exe //nologo ..\ToolPackage.vbs publish || exit /b 1
exit /b 0

:unit
"%CSC%" /nologo /codepage:65001 /r:System.Web.Extensions.dll /lib:%SystemRoot%\System32\WinMetadata /r:System.Runtime.dll,System.Runtime.InteropServices.WindowsRuntime.dll,Windows.Media.winmd,Windows.Foundation.winmd,Windows.Storage.winmd,Windows.System.winmd,Windows.ApplicationModel.winmd /out:WinTool.Tests.exe ..\WinTool.Core\*.cs ..\WinTool.Tests\*.cs || exit /b 1
WinTool.Tests.exe
exit /b %errorlevel%

:smoke
call :unit || exit /b 1
"%CSC%" %COMPILER_FLAGS% /define:WINTOOL_TEST /main:Smoke %RESOURCES% /out:Smoke.exe %FILES% ..\tests\Smoke.cs || exit /b 1
Smoke.exe
exit /b %errorlevel%

:sign
if not defined WINTOOL_SIGN_CERT exit /b 0
set "SIGN_FILE=%~1"
set "PSModulePath=%SystemRoot%\System32\WindowsPowerShell\v1.0\Modules"
powershell.exe -NoProfile -Command "$ErrorActionPreference='Stop'; $null=Get-Command Set-AuthenticodeSignature; $id=$env:WINTOOL_SIGN_CERT; if($id -notmatch '^[A-Fa-f0-9]{40}$'){throw 'Invalid thumbprint'}; $c=Get-Item -LiteralPath ('Cert:\CurrentUser\My\'+$id); $s=Set-AuthenticodeSignature -FilePath $env:SIGN_FILE -Certificate $c -HashAlgorithm SHA256; if($s.SignerCertificate.Thumbprint -ne $id){throw 'Signing failed'}; $s.StatusMessage"
exit /b %errorlevel%
