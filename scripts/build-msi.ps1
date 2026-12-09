# ============================================================================
#  VTZ Start - gera o instalador .msi a partir de dist\
#  Usa somente o que ja vem no Windows: Windows Installer (COM) + makecab.exe.
#  Nao precisa de WiX, Visual Studio nem downloads.
# ============================================================================
param([string]$Version = "1.0.0")
$ErrorActionPreference = 'Stop'

$root = Split-Path -Parent $PSScriptRoot
$dist = Join-Path $root 'dist'
if (-not (Test-Path (Join-Path $dist 'VTZStart.exe'))) { throw "dist\VTZStart.exe nao encontrado. Rode build.bat primeiro." }
$msiPath = Join-Path $dist ("VTZStart-" + $Version + "-x64.msi")
$work = Join-Path $env:TEMP ("vtzmsi-" + [guid]::NewGuid().ToString('N').Substring(0, 8))
New-Item -ItemType Directory -Path $work | Out-Null
if (Test-Path $msiPath) { Remove-Item $msiPath -Force }

# Codigos fixos (identificam o produto entre versoes) e codigos novos a cada build
$UpgradeCode = '{6B1F3C2E-8A4D-4E7B-9C21-5D0A7F3E9B14}'
$ProductCode = '{' + [guid]::NewGuid().ToString().ToUpper() + '}'
$PackageCode = '{' + [guid]::NewGuid().ToString().ToUpper() + '}'
$Guids = @{
  CExe = '{3E1C9A52-6F0B-4C47-A8D2-1B7E5F90C311}'; CBat = '{7A2D4B61-0C9E-4F35-B6A8-2D1F8E7C4422}'
  CDoc = '{91B3C7D4-5E2A-4B86-9F10-3C6D2A8B5533}'; CAssets = '{A4C5E6F7-1B2D-4E3F-8A9B-4D7E1C2F6644}'
  CLic = '{B5D6F7A8-2C3E-4F40-9BAC-5E8F2D3A7755}'; CRun = '{C6E7A8B9-3D4F-4051-ACBD-6F9A3E4B8866}'
}

# ---------------------------------------------------------------- COM helpers
$installer = New-Object -ComObject WindowsInstaller.Installer
# PowerShell wraps values that come from cmdlets (Join-Path, Get-Item...) and from functions in a PSObject.
# COM (IDispatch) does not understand that wrapper and fails with DISP_E_TYPEMISMATCH, so every object and
# every argument is unwrapped to the real .NET value before the call.
function Raw($x) { if ($null -eq $x) { return $null }; return $x.PSObject.BaseObject }
function ToArgs($a) {
  if ($null -eq $a) { return $null }
  $list = @($a)
  $r = New-Object 'object[]' $list.Count
  for ($i = 0; $i -lt $list.Count; $i++) { $r[$i] = Raw $list[$i] }
  return ,$r
}
$script:step = 'inicio'
function Call($o, [string]$m, $a) { $o = Raw $o; return $o.GetType().InvokeMember($m, [Reflection.BindingFlags]::InvokeMethod, $null, $o, (ToArgs $a)) }
function GetP($o, [string]$p, $a) { $o = Raw $o; return $o.GetType().InvokeMember($p, [Reflection.BindingFlags]::GetProperty, $null, $o, (ToArgs $a)) }
function SetP($o, [string]$p, $a) { $o = Raw $o; [void]$o.GetType().InvokeMember($p, [Reflection.BindingFlags]::SetProperty, $null, $o, (ToArgs $a)) }
trap { Write-Host ""; Write-Host ("  Etapa que falhou: " + $script:step) -ForegroundColor Red; break }

$script:step = 'criar o banco do MSI em ' + $msiPath
$db = Call $installer 'OpenDatabase' @([string]$msiPath, [int]3)   # msiOpenDatabaseModeCreate

function Sql([string]$q, $rec) {
  $script:step = 'SQL: ' + $q
  $v = Call $db 'OpenView' @($q)
  if ($null -ne $rec) { [void](Call $v 'Execute' @($rec)) } else { [void](Call $v 'Execute' $null) }
  [void](Call $v 'Close' $null)
}

$cols = @{
  Property = 'Property','Value'; Directory = 'Directory','Directory_Parent','DefaultDir'
  Component = 'Component','ComponentId','Directory_','Attributes','Condition','KeyPath'
  Feature = 'Feature','Feature_Parent','Title','Description','Display','Level','Directory_','Attributes'
  FeatureComponents = 'Feature_','Component_'
  File = 'File','Component_','FileName','FileSize','Version','Language','Attributes','Sequence'
  Media = 'DiskId','LastSequence','DiskPrompt','Cabinet','VolumeLabel','Source'
  Shortcut = 'Shortcut','Directory_','Name','Component_','Target','Arguments','Description','Hotkey','Icon_','IconIndex','ShowCmd','WkDir'
  Registry = 'Registry','Root','Key','Name','Value','Component_'
  CustomAction = 'Action','Type','Source','Target'
  InstallExecuteSequence = 'Action','Condition','Sequence'; InstallUISequence = 'Action','Condition','Sequence'
  Upgrade = 'UpgradeCode','VersionMin','VersionMax','Language','Attributes','Remove','ActionProperty'
}

function Ins([string]$table, [object[]]$vals) {
  $c = $cols[$table]
  if ($c.Count -ne $vals.Count) { throw "Tabela $table espera $($c.Count) valores, recebeu $($vals.Count)" }
  $script:step = 'inserir em ' + $table + ': ' + (($vals | ForEach-Object { if ($null -eq $_) { 'null' } else { [string]$_ } }) -join ' | ')
  $rec = Call $installer 'CreateRecord' @([int]$vals.Count)
  for ($i = 0; $i -lt $vals.Count; $i++) {
    $v = Raw $vals[$i]
    if ($null -eq $v) { continue }
    if ($v -is [int] -or $v -is [long] -or $v -is [int16]) { SetP $rec 'IntegerData' @([int]($i + 1), [int]$v) } else { SetP $rec 'StringData' @([int]($i + 1), [string]$v) }
  }
  $marks = (1..$vals.Count | ForEach-Object { '?' }) -join ', '
  $names = ($c | ForEach-Object { '`' + $_ + '`' }) -join ', '
  Sql ("INSERT INTO ``" + $table + "`` (" + $names + ") VALUES (" + $marks + ")") $rec
}

function InsStream([string]$table, [string]$name, [string]$file) {
  $script:step = 'gravar arquivo binario ' + $name + ' em ' + $table
  $rec = Call $installer 'CreateRecord' @(2)
  SetP $rec 'StringData' @([int]1, [string]$name)
  [void](Call $rec 'SetStream' @([int]2, [string]$file))
  Sql ("INSERT INTO ``" + $table + "`` (``Name``, ``Data``) VALUES (?, ?)") $rec
}

# ---------------------------------------------------------------- schema
$schema = @(
  'CREATE TABLE `Property` (`Property` CHAR(72) NOT NULL, `Value` LONGCHAR NOT NULL LOCALIZABLE PRIMARY KEY `Property`)',
  'CREATE TABLE `Directory` (`Directory` CHAR(72) NOT NULL, `Directory_Parent` CHAR(72), `DefaultDir` CHAR(255) NOT NULL LOCALIZABLE PRIMARY KEY `Directory`)',
  'CREATE TABLE `Component` (`Component` CHAR(72) NOT NULL, `ComponentId` CHAR(38), `Directory_` CHAR(72) NOT NULL, `Attributes` SHORT NOT NULL, `Condition` CHAR(255), `KeyPath` CHAR(72) PRIMARY KEY `Component`)',
  'CREATE TABLE `Feature` (`Feature` CHAR(38) NOT NULL, `Feature_Parent` CHAR(38), `Title` CHAR(64) LOCALIZABLE, `Description` CHAR(255) LOCALIZABLE, `Display` SHORT, `Level` SHORT NOT NULL, `Directory_` CHAR(72), `Attributes` SHORT NOT NULL PRIMARY KEY `Feature`)',
  'CREATE TABLE `FeatureComponents` (`Feature_` CHAR(38) NOT NULL, `Component_` CHAR(72) NOT NULL PRIMARY KEY `Feature_`, `Component_`)',
  'CREATE TABLE `File` (`File` CHAR(72) NOT NULL, `Component_` CHAR(72) NOT NULL, `FileName` CHAR(255) NOT NULL LOCALIZABLE, `FileSize` LONG NOT NULL, `Version` CHAR(72), `Language` CHAR(20), `Attributes` SHORT, `Sequence` LONG NOT NULL PRIMARY KEY `File`)',
  'CREATE TABLE `Media` (`DiskId` SHORT NOT NULL, `LastSequence` LONG NOT NULL, `DiskPrompt` CHAR(64) LOCALIZABLE, `Cabinet` CHAR(255), `VolumeLabel` CHAR(32), `Source` CHAR(72) PRIMARY KEY `DiskId`)',
  'CREATE TABLE `Shortcut` (`Shortcut` CHAR(72) NOT NULL, `Directory_` CHAR(72) NOT NULL, `Name` CHAR(128) NOT NULL LOCALIZABLE, `Component_` CHAR(72) NOT NULL, `Target` CHAR(72) NOT NULL, `Arguments` CHAR(255), `Description` CHAR(255) LOCALIZABLE, `Hotkey` SHORT, `Icon_` CHAR(72), `IconIndex` SHORT, `ShowCmd` SHORT, `WkDir` CHAR(72) PRIMARY KEY `Shortcut`)',
  'CREATE TABLE `Registry` (`Registry` CHAR(72) NOT NULL, `Root` SHORT NOT NULL, `Key` CHAR(255) NOT NULL LOCALIZABLE, `Name` CHAR(255) LOCALIZABLE, `Value` LONGCHAR LOCALIZABLE, `Component_` CHAR(72) NOT NULL PRIMARY KEY `Registry`)',
  'CREATE TABLE `CustomAction` (`Action` CHAR(72) NOT NULL, `Type` SHORT NOT NULL, `Source` CHAR(72), `Target` CHAR(255) PRIMARY KEY `Action`)',
  'CREATE TABLE `InstallExecuteSequence` (`Action` CHAR(72) NOT NULL, `Condition` CHAR(255), `Sequence` SHORT PRIMARY KEY `Action`)',
  'CREATE TABLE `InstallUISequence` (`Action` CHAR(72) NOT NULL, `Condition` CHAR(255), `Sequence` SHORT PRIMARY KEY `Action`)',
  'CREATE TABLE `Upgrade` (`UpgradeCode` CHAR(38) NOT NULL, `VersionMin` CHAR(20), `VersionMax` CHAR(20), `Language` CHAR(255), `Attributes` LONG NOT NULL, `Remove` CHAR(255), `ActionProperty` CHAR(72) NOT NULL PRIMARY KEY `UpgradeCode`, `VersionMin`, `VersionMax`, `Language`, `Attributes`)',
  'CREATE TABLE `Icon` (`Name` CHAR(72) NOT NULL, `Data` OBJECT NOT NULL PRIMARY KEY `Name`)'
)
foreach ($q in $schema) { Sql $q $null }

# ---------------------------------------------------------------- properties
$props = [ordered]@{
  ProductName = 'VTZ Start'; ProductVersion = $Version; Manufacturer = 'VTZ'; ProductLanguage = '1033'
  ProductCode = $ProductCode; UpgradeCode = $UpgradeCode; ALLUSERS = '1'
  ARPPRODUCTICON = 'vtz.ico'; ARPNOMODIFY = '1'; ARPCOMMENTS = 'Menu Iniciar personalizavel para Windows 10'
  SecureCustomProperties = 'OLDVERSIONFOUND'; MSIRESTARTMANAGERCONTROL = 'Disable'
}
foreach ($k in $props.Keys) { Ins 'Property' @($k, $props[$k]) }

# ---------------------------------------------------------------- directories
Ins 'Directory' @('TARGETDIR', $null, 'SourceDir')
Ins 'Directory' @('ProgramFiles64Folder', 'TARGETDIR', '.')
Ins 'Directory' @('System64Folder', 'TARGETDIR', '.')
Ins 'Directory' @('ProgramMenuFolder', 'TARGETDIR', '.')
Ins 'Directory' @('INSTALLDIR', 'ProgramFiles64Folder', 'VTZSTA~1|VTZ Start')
Ins 'Directory' @('ASSETSDIR', 'INSTALLDIR', 'assets')
Ins 'Directory' @('LICDIR', 'INSTALLDIR', 'LICENSES')

# ---------------------------------------------------------------- files (8.3 short names generated per folder)
$used = @{}
function ShortName([string]$dir, [string]$long) {
  $base = [IO.Path]::GetFileNameWithoutExtension($long); $ext = [IO.Path]::GetExtension($long).TrimStart('.')
  $valid = ($base -match '^[A-Za-z0-9_\-]{1,8}$') -and ($ext -match '^[A-Za-z0-9]{0,3}$') -and ($long.Split('.').Count -le 2)
  if ($valid -and -not $used.ContainsKey("$dir|$($long.ToUpper())")) { $used["$dir|$($long.ToUpper())"] = 1; return $long }
  $b = ($base.ToUpper() -replace '[^A-Z0-9]', ''); if ($b.Length -gt 6) { $b = $b.Substring(0, 6) }; if ($b.Length -eq 0) { $b = 'FILE' }
  $e = ($ext.ToUpper() -replace '[^A-Z0-9]', ''); if ($e.Length -gt 3) { $e = $e.Substring(0, 3) }
  for ($n = 1; $n -lt 100; $n++) {
    $s = "$b~$n" + $(if ($e) { ".$e" } else { '' })
    if (-not $used.ContainsKey("$dir|$s")) { $used["$dir|$s"] = 1; return "$s|$long" }
  }
  throw "Sem nome curto para $long"
}

$files = New-Object System.Collections.ArrayList
function AddFile([string]$key, [string]$comp, [string]$dir, [string]$path) {
  [void]$files.Add([pscustomobject]@{ Key = $key; Comp = $comp; Dir = $dir; Path = $path; Name = (Split-Path $path -Leaf) })
}
AddFile 'FExe' 'CExe' 'INSTALLDIR' (Join-Path $dist 'VTZStart.exe')
AddFile 'FBat' 'CBat' 'INSTALLDIR' (Join-Path $dist 'restaurar-menu-nativo.bat')
AddFile 'FDoc' 'CDoc' 'INSTALLDIR' (Join-Path $dist 'LEIA-ME.md')
$i = 0; Get-ChildItem (Join-Path $dist 'assets') -File | Sort-Object Name | ForEach-Object { $i++; AddFile ("FA$i") 'CAssets' 'ASSETSDIR' $_.FullName }
$i = 0; Get-ChildItem (Join-Path $dist 'LICENSES') -File | Sort-Object Name | ForEach-Object { $i++; AddFile ("FL$i") 'CLic' 'LICDIR' $_.FullName }

$exeVersion = (Get-Item (Join-Path $dist 'VTZStart.exe')).VersionInfo.FileVersion
if (-not $exeVersion) { $exeVersion = "$Version.0" }

$seq = 0
foreach ($f in $files) {
  $seq++
  $size = [int](Get-Item $f.Path).Length
  $ver = $(if ($f.Key -eq 'FExe') { $exeVersion } else { $null })
  Ins 'File' @($f.Key, $f.Comp, (ShortName $f.Dir $f.Name), $size, $ver, $null, 0, $seq)
}

# components: 256 = 64-bit; 260 = 64-bit + registry key path
$firstAsset = ($files | Where-Object { $_.Comp -eq 'CAssets' } | Select-Object -First 1).Key
$firstLic = ($files | Where-Object { $_.Comp -eq 'CLic' } | Select-Object -First 1).Key
Ins 'Component' @('CExe', $Guids.CExe, 'INSTALLDIR', 256, $null, 'FExe')
Ins 'Component' @('CBat', $Guids.CBat, 'INSTALLDIR', 256, $null, 'FBat')
Ins 'Component' @('CDoc', $Guids.CDoc, 'INSTALLDIR', 256, $null, 'FDoc')
Ins 'Component' @('CAssets', $Guids.CAssets, 'ASSETSDIR', 256, $null, $firstAsset)
Ins 'Component' @('CLic', $Guids.CLic, 'LICDIR', 256, $null, $firstLic)
Ins 'Component' @('CRun', $Guids.CRun, 'INSTALLDIR', 260, $null, 'RegRun')

Ins 'Feature' @('Main', $null, 'VTZ Start', 'Menu Iniciar personalizavel', 1, 1, 'INSTALLDIR', 0)
foreach ($c in 'CExe', 'CBat', 'CDoc', 'CAssets', 'CLic', 'CRun') { Ins 'FeatureComponents' @('Main', $c) }

# autostart for the installing user (the app manages it afterwards)
Ins 'Registry' @('RegRun', 1, 'Software\Microsoft\Windows\CurrentVersion\Run', 'VTZStart', '"[#FExe]" --autostart', 'CRun')

# Start menu shortcuts (all users)
Ins 'Shortcut' @('SStart', 'ProgramMenuFolder', 'VTZSTA~1|VTZ Start', 'CExe', '[#FExe]', $null, 'Menu Iniciar VTZ Start', $null, $null, $null, $null, 'INSTALLDIR')
Ins 'Shortcut' @('SStudio', 'ProgramMenuFolder', 'VTZSTU~1|VTZ Studio', 'CExe', '[#FExe]', '--studio', 'Editor visual do VTZ Start', $null, $null, $null, $null, 'INSTALLDIR')
Ins 'Shortcut' @('SRestore', 'ProgramMenuFolder', 'VTZRES~1|VTZ Start - Restaurar menu nativo', 'CBat', '[#FBat]', $null, 'Encerra o VTZ Start e volta ao menu nativo', $null, $null, $null, $null, 'INSTALLDIR')

# ---------------------------------------------------------------- custom actions
# 98   = exe in directory (34) + ignore exit code (64), synchronous
# 226  = exe in directory (34) + async, no wait (192)
# 3170 = exe in directory (34) + deferred (1024) + no impersonation (2048) + ignore exit code (64)
Ins 'CustomAction' @('VTZStop', 98, 'System64Folder', '"[System64Folder]taskkill.exe" /F /IM VTZStart.exe')
Ins 'CustomAction' @('VTZStopUI', 98, 'System64Folder', '"[System64Folder]taskkill.exe" /F /IM VTZStart.exe')
Ins 'CustomAction' @('VTZDeleteTask', 3170, 'System64Folder', '"[System64Folder]schtasks.exe" /Delete /TN "VTZ Start" /F')
Ins 'CustomAction' @('VTZLaunch', 226, 'INSTALLDIR', '"[WindowsFolder]explorer.exe" "[INSTALLDIR]VTZStart.exe"')

Ins 'Upgrade' @($UpgradeCode, '0.0.0', $Version, $null, 768, $null, 'OLDVERSIONFOUND')

# ---------------------------------------------------------------- sequences
$stopCond = $null  # always: also closes a copy running from dist\ before installing
$exec = @(
  @('FindRelatedProducts', $null, 25), @('LaunchConditions', $null, 100), @('ValidateProductID', $null, 700),
  @('CostInitialize', $null, 800), @('FileCost', $null, 900), @('CostFinalize', $null, 1000),
  @('VTZStop', $stopCond, 1350), @('InstallValidate', $null, 1400), @('InstallInitialize', $null, 1500),
  @('RemoveExistingProducts', $null, 1510), @('VTZDeleteTask', 'REMOVE~="ALL" AND NOT UPGRADINGPRODUCTCODE', 1520),
  @('ProcessComponents', $null, 1600), @('UnpublishFeatures', $null, 1800), @('RemoveRegistryValues', $null, 2600),
  @('RemoveShortcuts', $null, 3200), @('RemoveFiles', $null, 3500), @('InstallFiles', $null, 4000),
  @('CreateShortcuts', $null, 4500), @('WriteRegistryValues', $null, 5000), @('RegisterUser', $null, 6000),
  @('RegisterProduct', $null, 6100), @('PublishFeatures', $null, 6300), @('PublishProduct', $null, 6400),
  @('InstallFinalize', $null, 6600)
)
foreach ($a in $exec) { Ins 'InstallExecuteSequence' @($a[0], $a[1], [int]$a[2]) }
$ui = @(
  @('FindRelatedProducts', $null, 25), @('LaunchConditions', $null, 100), @('ValidateProductID', $null, 700),
  @('CostInitialize', $null, 800), @('FileCost', $null, 900), @('CostFinalize', $null, 1000),
  @('VTZStopUI', $stopCond, 1250), @('ExecuteAction', $null, 1300), @('VTZLaunch', 'NOT Installed AND NOT REMOVE', 1400)
)
foreach ($a in $ui) { Ins 'InstallUISequence' @($a[0], $a[1], [int]$a[2]) }

# ---------------------------------------------------------------- icon + cabinet
InsStream 'Icon' 'vtz.ico' (Join-Path $dist 'assets\vtz.ico')

$ddf = Join-Path $work 'vtz.ddf'
# Paths in .Set directives are relative to the working folder: user folders with spaces ("Victor Hugo") stay out of them.
$lines = @('.OPTION EXPLICIT', '.Set CabinetNameTemplate=vtz.cab', '.Set DiskDirectoryTemplate=.', '.Set Cabinet=on', '.Set Compress=on',
  '.Set CompressionType=MSZIP', '.Set MaxDiskSize=0', '.Set CabinetFileCountThreshold=0', '.Set FolderFileCountThreshold=0',
  '.Set FolderSizeThreshold=0', '.Set MaxCabinetSize=0', '.Set UniqueFiles=on', '.Set RptFileName=r.rpt', '.Set InfFileName=r.inf')
foreach ($f in $files) { $lines += ('"' + $f.Path + '" ' + $f.Key) }
[IO.File]::WriteAllLines($ddf, $lines, [Text.Encoding]::Default)
$script:step = 'compactar os arquivos (makecab)'
$mk = Start-Process -FilePath "$env:WINDIR\System32\makecab.exe" -ArgumentList @('/F', "`"$ddf`"") -WorkingDirectory $work -NoNewWindow -Wait -PassThru
$cab = Join-Path $work 'vtz.cab'
if ($mk.ExitCode -ne 0 -or -not (Test-Path $cab)) { throw "makecab falhou (codigo $($mk.ExitCode))." }

Ins 'Media' @(1, $seq, $null, '#vtz.cab', $null, $null)
InsStream '_Streams' 'vtz.cab' $cab

# ---------------------------------------------------------------- summary information
$script:step = 'informacoes de resumo do pacote'
$si = GetP $db 'SummaryInformation' @([int]20)
SetP $si 'Property' @([int]2, [string]'Installation Database')
SetP $si 'Property' @([int]3, [string]'VTZ Start')
SetP $si 'Property' @([int]4, [string]'VTZ')
SetP $si 'Property' @([int]5, [string]'Installer, Start Menu')
SetP $si 'Property' @([int]6, [string]('VTZ Start ' + $Version))
SetP $si 'Property' @([int]7, [string]'x64;1033')
SetP $si 'Property' @([int]9, [string]$PackageCode)
SetP $si 'Property' @([int]14, [int]200)
SetP $si 'Property' @([int]15, [int]2)
SetP $si 'Property' @([int]18, [string]'VTZ build-msi.ps1')
SetP $si 'Property' @([int]19, [int]2)
[void](Call $si 'Persist' $null)

$script:step = 'salvar o MSI'
[void](Call $db 'Commit' $null)
[void][Runtime.InteropServices.Marshal]::FinalReleaseComObject($db)
[void][Runtime.InteropServices.Marshal]::FinalReleaseComObject($installer)
Remove-Item $work -Recurse -Force -ErrorAction SilentlyContinue

Write-Host ""
Write-Host "  [OK] $msiPath" -ForegroundColor Green
Write-Host "       $($files.Count) arquivos, versao $Version"
