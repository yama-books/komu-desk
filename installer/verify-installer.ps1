# Runs only on a fresh hosted Windows job with fictional canaries.
param([Parameter(Mandatory=$true)][string]$Setup)
$ErrorActionPreference='Stop'
$Setup=(Resolve-Path $Setup).Path
$key='HKCU:\Software\KOMU DESK\Installer'
$data=Join-Path $env:LOCALAPPDATA 'KOMU DESK'
$target=Join-Path $env:LOCALAPPDATA 'Programs\KOMU DESK CI Install'
$unknown=Join-Path $env:LOCALAPPDATA 'Programs\KOMU DESK CI Occupied'
$desktop=[Environment]::GetFolderPath('DesktopDirectory')
$programs=[Environment]::GetFolderPath('Programs')
$startup=[Environment]::GetFolderPath('Startup')
$desktopLink=Join-Path $desktop 'KOMU DESK.lnk'
$menuLink=Join-Path $programs 'KOMU DESK\KOMU DESK.lnk'
$startLink=Join-Path $startup 'KOMU DESK.lnk'
foreach($item in @($key,$data,$target,$unknown,$desktopLink,$menuLink,$startLink)) {
  if(Test-Path $item){ throw "Fixture already exists; refusing to touch $item" }
}
function Invoke-Setup([string]$dir,[string]$tasks,[string]$log,[bool]$expectSuccess) {
  $p=Start-Process -FilePath $Setup -ArgumentList @('/VERYSILENT','/SUPPRESSMSGBOXES','/NORESTART','/LANG=japanese',('/DIR="'+$dir+'"'),('/TASKS="'+$tasks+'"'),('/LOG="'+$log+'"')) -PassThru
  if(!$p.WaitForExit(120000)){ $p.Kill(); throw 'Installer timed out' }
  if(($p.ExitCode -eq 0) -ne $expectSuccess){ if(Test-Path $log){Get-Content $log -Tail 40}; throw "Unexpected install exit code $($p.ExitCode)" }
}
function Assert-Link([string]$path) {
  if(!(Test-Path $path)){throw "Missing shortcut: $path"}
  $lnk=(New-Object -ComObject WScript.Shell).CreateShortcut($path)
  if($lnk.TargetPath -ne (Join-Path $target 'KOMU-DESK.exe') -or $lnk.Arguments -ne ''){throw "Shortcut target mismatch: $path"}
}
New-Item -ItemType Directory -Path (Join-Path $data 'PrivateData'),$unknown -Force | Out-Null
$canary=Join-Path $data 'PrivateData\fictional-preserve.txt'
$outside=Join-Path $unknown 'untouched.txt'
Set-Content $canary 'FICTIONAL-PRIVATE-CANARY'
Set-Content $outside 'FICTIONAL-UNRELATED-CANARY'
Invoke-Setup $unknown 'desktopicon' "$PWD\installer-reject-occupied.log" $false
Invoke-Setup $data 'desktopicon' "$PWD\installer-reject-data.log" $false
if((Get-Content $outside -Raw).Trim() -ne 'FICTIONAL-UNRELATED-CANARY'){throw 'Unrelated file changed'}
Invoke-Setup $target 'desktopicon,startup' "$PWD\installer-first.log" $true
$exe=Join-Path $target 'KOMU-DESK.exe'
if(!(Test-Path $exe)){throw 'Missing installed executable'}
if((Get-ItemProperty $key).InstallDir -ne $target){throw 'Registration mismatch'}
$uninstaller=Get-ChildItem $target -Filter 'unins*.exe' | Select-Object -First 1
if(!$uninstaller){throw 'Missing uninstaller'}
$arp=Get-ItemProperty 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\*' | Where-Object {$_.DisplayName -like 'KOMU DESK*'}
if(!$arp -or $arp.InstallLocation.TrimEnd('\') -ne $target){throw 'Missing per-user installed app entry'}
Assert-Link $menuLink
Assert-Link $desktopLink
Assert-Link $startLink
$p=Start-Process -FilePath $exe -ArgumentList @('--smoke','installed-smoke.png') -PassThru
if(!$p.WaitForExit(30000)){ $p.Kill(); throw 'Installed app timed out' }
if($p.ExitCode -ne 0 -or !(Test-Path installed-smoke.png)){throw 'Installed app smoke failed'}
$junction=Join-Path $target 'unsafe-link'
New-Item -ItemType Junction -Path $junction -Target $unknown | Out-Null
Invoke-Setup $target 'desktopicon' "$PWD\installer-reject-link.log" $false
[IO.Directory]::Delete($junction)
if((Get-Content $outside -Raw).Trim() -ne 'FICTIONAL-UNRELATED-CANARY'){throw 'Junction destination changed'}
Invoke-Setup $target 'desktopicon' "$PWD\installer-reinstall.log" $true
Assert-Link $menuLink
Assert-Link $desktopLink
if(Test-Path $startLink){throw 'Deselected startup link remains'}
$p=Start-Process -FilePath $uninstaller.FullName -ArgumentList @('/VERYSILENT','/SUPPRESSMSGBOXES','/NORESTART') -PassThru
if(!$p.WaitForExit(120000)){ $p.Kill(); throw 'Uninstall timed out' }
if($p.ExitCode -ne 0){throw 'Uninstall failed'}
for($i=0;$i -lt 30 -and (Test-Path $exe);$i++){Start-Sleep -Seconds 1}
foreach($item in @($exe,$desktopLink,$menuLink,$startLink)){if(Test-Path $item){throw "Installed entry remains: $item"}}
if((Get-Content $canary -Raw).Trim() -ne 'FICTIONAL-PRIVATE-CANARY'){throw 'Private canary changed'}
if((Get-Content $outside -Raw).Trim() -ne 'FICTIONAL-UNRELATED-CANARY'){throw 'Unrelated file changed'}
if(Test-Path $key){if((Get-ItemProperty $key -ErrorAction Stop).InstallDir){throw 'Registration remains'}}
Write-Host 'Installer: destination guard, local installation, HKCU registration, Start/Desktop/startup links, installed app smoke, task deselection, uninstall, private canary preservation PASS'
