Option Explicit
Dim inst,db,si,fso,sz,fileVersion,version
Set inst=CreateObject("WindowsInstaller.Installer")
Set fso=CreateObject("Scripting.FileSystemObject")
fileVersion=fso.GetFileVersion("WinTool.exe")
version=Left(fileVersion,InStrRev(fileVersion,".")-1)
If WScript.Arguments.Count>0 Then
  If WScript.Arguments(0)="publish" Then
    fso.CopyFile "WinTool.msi","WinTool-Setup-" & version & ".msi",True
    WScript.Echo "WinTool-Setup-" & version & ".msi"
    WScript.Quit 0
  End If
End If
sz=fso.GetFile("WinTool.exe").Size
Set db=inst.OpenDatabase(fso.GetAbsolutePathName("WinTool.msi"),3)
Sub Sql(s)
  Dim v
  On Error Resume Next
  Set v=db.OpenView(s)
  v.Execute
  If Err.Number<>0 Then
    WScript.Echo s & " " & Err.Description
    WScript.Quit 1
  End If
  v.Close
End Sub
Sub PutBlob(s,n)
  Dim v,r
  Set v=db.OpenView(s)
  Set r=inst.CreateRecord(1)
  r.SetStream 1,fso.GetAbsolutePathName(n)
  v.Execute r
  v.Close
End Sub
Sql "CREATE TABLE `Property` (`Property` CHAR(72) NOT NULL, `Value` CHAR(0) NOT NULL PRIMARY KEY `Property`)"
Sql "INSERT INTO `Property` (`Property`, `Value`) VALUES ('ProductCode', '{A9206909-DFBA-45CD-B5EC-B2D835A634D2}')"
Sql "INSERT INTO `Property` (`Property`, `Value`) VALUES ('UpgradeCode', '{DF83DB8D-F192-4BB9-9528-C4CDEB0201E6}')"
Sql "INSERT INTO `Property` (`Property`, `Value`) VALUES ('ProductName', 'All in Windows " & version & "')"
Sql "INSERT INTO `Property` (`Property`, `Value`) VALUES ('ProductVersion', '" & version & "')"
Sql "INSERT INTO `Property` (`Property`, `Value`) VALUES ('ProductLanguage', '1033')"
Sql "INSERT INTO `Property` (`Property`, `Value`) VALUES ('Manufacturer', 'Lorin')"
Sql "INSERT INTO `Property` (`Property`, `Value`) VALUES ('ARPNOMODIFY', '1')"
Sql "INSERT INTO `Property` (`Property`, `Value`) VALUES ('ARPPRODUCTICON', 'WinTool.ico')"
Sql "INSERT INTO `Property` (`Property`, `Value`) VALUES ('InstallMode', 'Typical')"
Sql "CREATE TABLE `Directory` (`Directory` CHAR(72) NOT NULL, `Directory_Parent` CHAR(72), `DefaultDir` CHAR(255) NOT NULL LOCALIZABLE PRIMARY KEY `Directory`)"
Sql "INSERT INTO `Directory` (`Directory`, `DefaultDir`) VALUES ('TARGETDIR', 'SourceDir')"
Sql "INSERT INTO `Directory` (`Directory`, `Directory_Parent`, `DefaultDir`) VALUES ('LocalAppDataFolder', 'TARGETDIR', '.')"
Sql "INSERT INTO `Directory` (`Directory`, `Directory_Parent`, `DefaultDir`) VALUES ('ProgramsDir', 'LocalAppDataFolder', 'Programs')"
Sql "INSERT INTO `Directory` (`Directory`, `Directory_Parent`, `DefaultDir`) VALUES ('INSTALLDIR', 'ProgramsDir', 'WinTool')"
Sql "INSERT INTO `Directory` (`Directory`, `Directory_Parent`, `DefaultDir`) VALUES ('DesktopFolder', 'TARGETDIR', '.')"
Sql "INSERT INTO `Directory` (`Directory`, `Directory_Parent`, `DefaultDir`) VALUES ('ProgramMenuFolder', 'TARGETDIR', '.')"
Sql "CREATE TABLE `Component` (`Component` CHAR(72) NOT NULL, `ComponentId` CHAR(38), `Directory_` CHAR(72) NOT NULL, `Attributes` SHORT NOT NULL, `Condition` CHAR(255), `KeyPath` CHAR(72) PRIMARY KEY `Component`)"
Sql "INSERT INTO `Component` (`Component`, `ComponentId`, `Directory_`, `Attributes`, `KeyPath`) VALUES ('Island', '{42A994FA-FBB8-4D30-B34B-DB85283C901A}', 'INSTALLDIR', 0, 'WinTool.exe')"
Sql "CREATE TABLE `Feature` (`Feature` CHAR(38) NOT NULL, `Feature_Parent` CHAR(38), `Title` CHAR(64) LOCALIZABLE, `Description` CHAR(255) LOCALIZABLE, `Display` SHORT, `Level` SHORT NOT NULL, `Directory_` CHAR(72), `Attributes` SHORT NOT NULL PRIMARY KEY `Feature`)"
Sql "INSERT INTO `Feature` (`Feature`, `Title`, `Display`, `Level`, `Directory_`, `Attributes`) VALUES ('Main', 'All in Windows', 1, 1, 'INSTALLDIR', 0)"
Sql "CREATE TABLE `FeatureComponents` (`Feature_` CHAR(38) NOT NULL, `Component_` CHAR(72) NOT NULL PRIMARY KEY `Feature_`, `Component_`)"
Sql "INSERT INTO `FeatureComponents` (`Feature_`, `Component_`) VALUES ('Main', 'Island')"
Sql "CREATE TABLE `File` (`File` CHAR(72) NOT NULL, `Component_` CHAR(72) NOT NULL, `FileName` CHAR(255) NOT NULL LOCALIZABLE, `FileSize` LONG NOT NULL, `Version` CHAR(72), `Language` CHAR(20), `Attributes` SHORT, `Sequence` SHORT NOT NULL PRIMARY KEY `File`)"
Sql "INSERT INTO `File` (`File`, `Component_`, `FileName`, `FileSize`, `Version`, `Attributes`, `Sequence`) VALUES ('WinTool.exe', 'Island', 'WinTool.exe', " & sz & ", '" & fileVersion & "', 512, 1)"
Sql "CREATE TABLE `Media` (`DiskId` SHORT NOT NULL, `LastSequence` LONG NOT NULL, `DiskPrompt` CHAR(64) LOCALIZABLE, `Cabinet` CHAR(255), `VolumeLabel` CHAR(32), `Source` CHAR(72) PRIMARY KEY `DiskId`)"
Sql "INSERT INTO `Media` (`DiskId`, `LastSequence`, `Cabinet`) VALUES (1, 1, '#island.cab')"
Sql "CREATE TABLE `Shortcut` (`Shortcut` CHAR(72) NOT NULL, `Directory_` CHAR(72) NOT NULL, `Name` CHAR(128) NOT NULL LOCALIZABLE, `Component_` CHAR(72) NOT NULL, `Target` CHAR(72) NOT NULL, `Arguments` CHAR(255), `Description` CHAR(255) LOCALIZABLE, `Hotkey` SHORT, `Icon_` CHAR(72), `IconIndex` SHORT, `ShowCmd` SHORT, `WkDir` CHAR(72) PRIMARY KEY `Shortcut`)"
Sql "INSERT INTO `Shortcut` (`Shortcut`, `Directory_`, `Name`, `Component_`, `Target`, `Description`, `Icon_`, `IconIndex`, `ShowCmd`, `WkDir`) VALUES ('Link0', 'DesktopFolder', 'AIW|All in Windows', 'Island', '[#WinTool.exe]', 'All in Windows', 'WinTool.ico', 0, 1, 'INSTALLDIR')"
Sql "INSERT INTO `Shortcut` (`Shortcut`, `Directory_`, `Name`, `Component_`, `Target`, `Description`, `Icon_`, `IconIndex`, `ShowCmd`, `WkDir`) VALUES ('Link1', 'ProgramMenuFolder', 'AIW|All in Windows', 'Island', '[#WinTool.exe]', 'All in Windows', 'WinTool.ico', 0, 1, 'INSTALLDIR')"
Sql "CREATE TABLE `Icon` (`Name` CHAR(72) NOT NULL, `Data` OBJECT NOT NULL PRIMARY KEY `Name`)"
Sql "CREATE TABLE `Registry` (`Registry` CHAR(72) NOT NULL, `Root` SHORT NOT NULL, `Key` CHAR(255) NOT NULL LOCALIZABLE, `Name` CHAR(255) LOCALIZABLE, `Value` CHAR(0) LOCALIZABLE, `Component_` CHAR(72) NOT NULL PRIMARY KEY `Registry`)"
Sql "INSERT INTO `Registry` (`Registry`, `Root`, `Key`, `Name`, `Component_`) VALUES ('Prefs', 1, 'Software\WinTool', '-', 'Island')"
Sql "CREATE TABLE `CustomAction` (`Action` CHAR(72) NOT NULL, `Type` SHORT NOT NULL, `Source` CHAR(72), `Target` CHAR(255) PRIMARY KEY `Action`)"
Sql "INSERT INTO `CustomAction` (`Action`, `Type`, `Source`, `Target`) VALUES ('CloseIsland', 82, 'WinTool.exe', '--uninstall')"
Sql "CREATE TABLE `InstallExecuteSequence` (`Action` CHAR(72) NOT NULL, `Condition` CHAR(255), `Sequence` SHORT PRIMARY KEY `Action`)"
Sql "INSERT INTO `InstallExecuteSequence` (`Action`, `Sequence`) VALUES ('CostInitialize', 800)"
Sql "INSERT INTO `InstallExecuteSequence` (`Action`, `Sequence`) VALUES ('FileCost', 900)"
Sql "INSERT INTO `InstallExecuteSequence` (`Action`, `Sequence`) VALUES ('CostFinalize', 1000)"
Sql "INSERT INTO `InstallExecuteSequence` (`Action`, `Condition`, `Sequence`) VALUES ('CloseIsland', 'Installed AND REMOVE=""ALL"" AND NOT UPGRADINGPRODUCTCODE', 1100)"
Sql "INSERT INTO `InstallExecuteSequence` (`Action`, `Sequence`) VALUES ('InstallValidate', 1400)"
Sql "INSERT INTO `InstallExecuteSequence` (`Action`, `Sequence`) VALUES ('InstallInitialize', 1500)"
Sql "INSERT INTO `InstallExecuteSequence` (`Action`, `Sequence`) VALUES ('ProcessComponents', 1600)"
Sql "INSERT INTO `InstallExecuteSequence` (`Action`, `Sequence`) VALUES ('UnpublishFeatures', 1800)"
Sql "INSERT INTO `InstallExecuteSequence` (`Action`, `Sequence`) VALUES ('RemoveRegistryValues', 2600)"
Sql "INSERT INTO `InstallExecuteSequence` (`Action`, `Sequence`) VALUES ('RemoveShortcuts', 3200)"
Sql "INSERT INTO `InstallExecuteSequence` (`Action`, `Sequence`) VALUES ('RemoveFiles', 3500)"
Sql "INSERT INTO `InstallExecuteSequence` (`Action`, `Sequence`) VALUES ('InstallFiles', 4000)"
Sql "INSERT INTO `InstallExecuteSequence` (`Action`, `Sequence`) VALUES ('CreateShortcuts', 4500)"
Sql "INSERT INTO `InstallExecuteSequence` (`Action`, `Sequence`) VALUES ('WriteRegistryValues', 5000)"
Sql "INSERT INTO `InstallExecuteSequence` (`Action`, `Sequence`) VALUES ('RegisterUser', 6000)"
Sql "INSERT INTO `InstallExecuteSequence` (`Action`, `Sequence`) VALUES ('RegisterProduct', 6100)"
Sql "INSERT INTO `InstallExecuteSequence` (`Action`, `Sequence`) VALUES ('PublishFeatures', 6300)"
Sql "INSERT INTO `InstallExecuteSequence` (`Action`, `Sequence`) VALUES ('PublishProduct', 6400)"
Sql "INSERT INTO `InstallExecuteSequence` (`Action`, `Sequence`) VALUES ('InstallFinalize', 6600)"
PutBlob "INSERT INTO `Icon` (`Name`,`Data`) VALUES ('WinTool.ico',?)","WinTool.ico"
PutBlob "INSERT INTO `_Streams` (`Name`,`Data`) VALUES ('island.cab',?)","island.cab"
Set si=db.SummaryInformation(20)
si.Property(1)=1252
si.Property(2)="Installation Database"
si.Property(3)="All in Windows " & version
si.Property(4)="Lorin"
si.Property(7)="Intel;1033"
si.Property(9)="{BDA3F4A0-0C12-4A8C-AAAD-573011580908}"
si.Property(14)=200
si.Property(15)=10
si.Persist
db.Commit
WScript.Echo "Package ready"
