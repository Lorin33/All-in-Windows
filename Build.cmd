@echo off
setlocal
cd /d "%~dp0"
if not exist build mkdir build || exit /b 1
cd build || exit /b 1
set "CSC=%SystemRoot%\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
set "FILES=..\Tool.cs ..\Monitor.cs ..\Home.cs ..\Integrations.cs ..\Connections.cs ..\Player.cs ..\GameInfo.cs ..\MediaBridge.cs ..\SessionVolume.cs ..\Updates.cs ..\Removal.cs ..\GameTool.cs ..\Quality.cs ..\Utilities.cs ..\ShellLayout.cs"
if /I "%~1"=="test" goto smoke
"%CSC%" /nologo /codepage:65001 /out:Mallet.exe ..\Mallet.cs || exit /b 1
Mallet.exe WinTool.ico || exit /b 1
"%CSC%" /nologo /codepage:65001 /win32manifest:..\WinTool.manifest /optimize+ /r:Accessibility.dll,System.Web.Extensions.dll /lib:%SystemRoot%\Microsoft.NET\Framework64\v4.0.30319\WPF /r:UIAutomationClient.dll,UIAutomationTypes.dll,WindowsBase.dll,System.ServiceProcess.dll,System.Security.dll,PresentationCore.dll /lib:%SystemRoot%\System32\WinMetadata /r:System.Runtime.dll,System.Runtime.InteropServices.WindowsRuntime.dll,Windows.Media.winmd,Windows.Foundation.winmd,Windows.Storage.winmd,Windows.System.winmd,Windows.ApplicationModel.winmd /target:winexe /win32icon:WinTool.ico /resource:..\banner.bin,WinTool.Banner /resource:..\PresentMon\PresentMon-2.6.1-x64.exe,WinTool.Counter /resource:..\PresentMon\LICENSE.txt,WinTool.License /resource:..\PresentMon\THIRD_PARTY.txt,WinTool.Notices /out:WinTool.exe %FILES% || exit /b 1
call :sign WinTool.exe || exit /b 1
makecab.exe /D CompressionType=MSZIP WinTool.exe island.cab >nul || exit /b 1
cscript.exe //nologo ..\ToolPackage.vbs || exit /b 1
call :sign WinTool.msi || exit /b 1
cscript.exe //nologo ..\ToolPackage.vbs publish || exit /b 1
exit /b 0

:smoke
"%CSC%" /nologo /codepage:65001 /win32manifest:..\WinTool.manifest /optimize+ /r:Accessibility.dll,System.Web.Extensions.dll /lib:%SystemRoot%\Microsoft.NET\Framework64\v4.0.30319\WPF /r:UIAutomationClient.dll,UIAutomationTypes.dll,WindowsBase.dll,System.ServiceProcess.dll,System.Security.dll,PresentationCore.dll /lib:%SystemRoot%\System32\WinMetadata /r:System.Runtime.dll,System.Runtime.InteropServices.WindowsRuntime.dll,Windows.Media.winmd,Windows.Foundation.winmd,Windows.Storage.winmd,Windows.System.winmd,Windows.ApplicationModel.winmd /define:WINTOOL_TEST /main:Smoke /resource:..\banner.bin,WinTool.Banner /resource:..\PresentMon\PresentMon-2.6.1-x64.exe,WinTool.Counter /resource:..\PresentMon\LICENSE.txt,WinTool.License /resource:..\PresentMon\THIRD_PARTY.txt,WinTool.Notices /out:Smoke.exe %FILES% ..\tests\Smoke.cs || exit /b 1
Smoke.exe
exit /b %errorlevel%

:sign
if not defined WINTOOL_SIGN_CERT exit /b 0
set "SIGN_FILE=%~1"
set "PSModulePath=%SystemRoot%\System32\WindowsPowerShell\v1.0\Modules"
powershell.exe -NoProfile -Command "$ErrorActionPreference='Stop'; $null=Get-Command Set-AuthenticodeSignature; $id=$env:WINTOOL_SIGN_CERT; if($id -notmatch '^[A-Fa-f0-9]{40}$'){throw 'Invalid thumbprint'}; $c=Get-Item -LiteralPath ('Cert:\CurrentUser\My\'+$id); $s=Set-AuthenticodeSignature -FilePath $env:SIGN_FILE -Certificate $c -HashAlgorithm SHA256; if($s.SignerCertificate.Thumbprint -ne $id){throw 'Signing failed'}; $s.StatusMessage"
exit /b %errorlevel%
