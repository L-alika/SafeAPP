$ErrorActionPreference='Stop'
$root=Split-Path -Parent $PSScriptRoot
$dist=(Resolve-Path -LiteralPath (Join-Path $root 'dist')).Path
$id=[Guid]::NewGuid().ToString('N')
$lab=Join-Path $dist ('release-qa-'+$id)
New-Item -ItemType Directory -Path $lab | Out-Null
$rk='Software\Microsoft\Windows\CurrentVersion\Uninstall\ServerInspection.QA_'+$id
$key='HKCU:\'+$rk
$install=Join-Path $lab 'ServerInspection'
$package=Join-Path $lab 'QA-Setup.exe'
function Check($condition,[string]$message){if(!$condition){throw $message}}
function Install-QA {
 $p=Start-Process -FilePath $package -ArgumentList ('/S /D='+$install) -WindowStyle Hidden -PassThru
 if(!$p.WaitForExit(90000)){$p.Kill();throw 'Install timed out'}
 Check ($p.ExitCode -eq 0) ('Installer failed: '+$p.ExitCode)
 Check (Test-Path -LiteralPath $key) 'Windows Apps registration was not created'
 $data=Get-ItemProperty -LiteralPath $key
 Check ($data.DisplayVersion -eq '0.6.1') 'Wrong registered version'
 Check ($data.InstallLocation -eq $install) 'Wrong registered destination'
 Check ($data.UninstallString -eq ('"'+(Join-Path $install 'Uninstall.exe')+'"')) 'Apps uninstall command points elsewhere'
 Check (Test-Path -LiteralPath (Join-Path $install 'app-0.6.1\ServerInspection.exe')) 'Native app missing'
 Check (Test-Path -LiteralPath (Join-Path $install 'app-0.6.1\.inspection-files')) 'Install receipt missing'
 Check (Test-Path -LiteralPath (Join-Path $install 'Test-Shortcuts\Start\巡航服务器巡检.lnk')) 'Start Menu shortcut missing'
}
function Uninstall-QA([bool]$mustRemove){
 $data=Get-ItemProperty -LiteralPath $key
 $stub=$data.UninstallString.Trim('"')
 Check ($stub -eq (Join-Path $install 'Uninstall.exe')) 'Unexpected uninstall program; refusing to run'
 $p=Start-Process -FilePath $stub -ArgumentList '/S' -WindowStyle Hidden -PassThru
 if(!$p.WaitForExit(35000)){$p.Kill();throw 'Uninstaller stub timed out'}
 if($mustRemove){
  for($i=0;$i -lt 120 -and (Test-Path -LiteralPath $key);$i++){Start-Sleep -Milliseconds 175}
  Check (!(Test-Path -LiteralPath $key)) 'Windows Apps registration was not removed by its registered uninstaller'
  Check (!(Test-Path -LiteralPath (Join-Path $install 'app-0.6.1\ServerInspection.exe'))) 'App files still installed'
  Check (!(Test-Path -LiteralPath (Join-Path $install 'Test-Shortcuts\Start\巡航服务器巡检.lnk'))) 'Shortcut still exists'
 }else {
  Start-Sleep -Seconds 4
  Check (Test-Path -LiteralPath $key) 'Uninstaller removed registration while files were in use'
  Check (Test-Path -LiteralPath (Join-Path $install 'app-0.6.1\ServerInspection.exe')) 'Uninstaller partially removed app while runtime was locked'
 }
}
try {
 & (Join-Path $PSScriptRoot 'build-release.ps1') -SkipPortable -QA -QaRegistry $rk -QaOutput $package
 Install-QA
 $native=Join-Path $install 'app-0.6.1\ServerInspection.exe';$nativeLab=Join-Path $lab ('native-test-installed-'+$id)
 $p=Start-Process -FilePath $native -ArgumentList @('--native-smoke',$nativeLab) -WindowStyle Hidden -PassThru
 if(!$p.WaitForExit(65000)){$p.Kill();throw 'Installed native workspace test timed out'}
 $console=Join-Path $nativeLab 'native-smoke.txt';if(Test-Path -LiteralPath $console){Get-Content -LiteralPath $console}
 Check ($p.ExitCode -eq 0 -and (Test-Path -LiteralPath $console)) 'Installed native workbench failed'
 $work=Join-Path $install 'workspace'
 Check (!(Test-Path -LiteralPath (Join-Path $work 'data\demo.sqlite'))) 'Demo store should not be created'
 $history=Join-Path $work 'data\inspection.sqlite'
 Check (Test-Path -LiteralPath $history) 'Workspace database missing'
 $file=Join-Path $work 'config.local.json'
 Set-Content -LiteralPath $file -Value '{"targets":[]}' -Encoding ascii
 $sha=(Get-FileHash -LiteralPath $file -Algorithm SHA256).Hash
 $before=(Get-FileHash -LiteralPath $history -Algorithm SHA256).Hash
 $lock=[IO.File]::Open((Join-Path $install 'app-0.6.1\node.exe'),[IO.FileMode]::Open,[IO.FileAccess]::Read,[IO.FileShare]::None)
 try{Uninstall-QA $false}finally{$lock.Dispose()}
 Uninstall-QA $true
 Check (($sha -eq (Get-FileHash -LiteralPath $file -Algorithm SHA256).Hash) -and ($before -eq (Get-FileHash -LiteralPath $history -Algorithm SHA256).Hash)) 'Uninstall altered preserved data'
 Write-Output 'PASS: installed real empty Windows workbench, app-list command, locked-file denial and clean uninstall preserving database/config'
 $legacy=Join-Path $install 'app-0.4.0';New-Item -ItemType Directory -Path $legacy | Out-Null
 $files=@('ServerInspection.exe','Uninstall.exe','node.exe','README.md','config.example.json')
 foreach($n in $files){Set-Content -LiteralPath (Join-Path $legacy $n) -Value 'isolated legacy fixture' -Encoding ascii}
 Set-Content -LiteralPath (Join-Path $legacy '.inspection-files') -Value $files -Encoding ascii
 New-Item -Path $key -Force|Out-Null
 New-ItemProperty -LiteralPath $key -Name 'DisplayVersion' -Value '0.4.0' -Force | Out-Null
 New-ItemProperty -LiteralPath $key -Name 'InstallLocation' -Value $install -Force | Out-Null
 New-ItemProperty -LiteralPath $key -Name 'SystemComponent' -Value 1 -PropertyType DWord -Force | Out-Null
 $desk=Join-Path $install 'Test-Shortcuts\Desktop\巡航服务器巡检.lnk'
 New-Item -ItemType Directory -Path (Split-Path -Parent $desk) -Force | Out-Null
 $wsh=New-Object -ComObject WScript.Shell
 $fixture=Join-Path $lab 'desktop-fixture.lnk'
 $link=$wsh.CreateShortcut($fixture); $link.TargetPath=Join-Path $legacy 'ServerInspection.exe';$link.Save(); Copy-Item -LiteralPath $fixture -Destination $desk
 Install-QA
 Copy-Item -LiteralPath $desk -Destination $fixture -Force
 Check ($wsh.CreateShortcut($fixture).TargetPath -eq $native) 'Existing legacy desktop shortcut was not updated'
 Check ((Get-ItemProperty -LiteralPath $key).PreviousLegacy -eq '0.4.0') 'Legacy migration was not recorded'
 Check (($sha -eq (Get-FileHash -LiteralPath $file -Algorithm SHA256).Hash) -and ($before -eq (Get-FileHash -LiteralPath $history -Algorithm SHA256).Hash)) 'Upgrade altered preserved data'
 Uninstall-QA $true
 Check (!(Test-Path -LiteralPath $desk)) 'Migrated desktop shortcut survived uninstall'
 Check (!(Test-Path -LiteralPath $legacy)) 'Owned legacy executable files were not cleaned on uninstall'
 Check (($sha -eq (Get-FileHash -LiteralPath $file -Algorithm SHA256).Hash) -and ($before -eq (Get-FileHash -LiteralPath $history -Algorithm SHA256).Hash)) 'Migrated uninstall altered preserved data'
 $snap=Join-Path $nativeLab 'native-smoke.empty.png'
 if(Test-Path -LiteralPath $snap){Copy-Item -LiteralPath $snap -Destination (Join-Path $dist 'Desktop-Empty.png') -Force}
 foreach($kind in @('notifications','analysis','report','model')){$screen=Join-Path $nativeLab ('native-smoke.'+$kind+'.png');if(Test-Path -LiteralPath $screen){Copy-Item -LiteralPath $screen -Destination (Join-Path $dist ('Desktop-'+$kind+'.png')) -Force}}
 Write-Output 'PASS: 0.4 registration migration, owned legacy cleanup via new uninstall, existing workspace unchanged'
 $legacy5=Join-Path $install 'app-0.5.0'
 foreach($dir in @($legacy,$legacy5)){
  New-Item -ItemType Directory -Path $dir | Out-Null
  foreach($n in $files){Set-Content -LiteralPath (Join-Path $dir $n) -Value 'isolated previous fixture' -Encoding ascii}
  Set-Content -LiteralPath (Join-Path $dir '.inspection-files') -Value $files -Encoding ascii
 }
 New-Item -Path $key -Force | Out-Null
 New-ItemProperty -LiteralPath $key -Name 'DisplayVersion' -Value '0.5.0' -Force | Out-Null
 New-ItemProperty -LiteralPath $key -Name 'InstallLocation' -Value $install -Force | Out-Null
 New-ItemProperty -LiteralPath $key -Name 'PreviousLegacy' -Value '0.4.0' -Force | Out-Null
 New-ItemProperty -LiteralPath $key -Name 'SystemComponent' -Value 1 -PropertyType DWord -Force | Out-Null
 Install-QA
 Check ((Get-ItemProperty -LiteralPath $key).PreviousLegacy -eq '0.4.0;0.5.0') 'Multiple legacy versions not recorded'
 Uninstall-QA $true
 Check (!(Test-Path -LiteralPath $legacy) -and !(Test-Path -LiteralPath $legacy5)) 'Old owned versions remained'
 Check (($sha -eq (Get-FileHash -LiteralPath $file -Algorithm SHA256).Hash) -and ($before -eq (Get-FileHash -LiteralPath $history -Algorithm SHA256).Hash)) '0.5 upgrade changed workspace'
 Write-Output 'PASS: 0.5 upgrade and both previous versions cleaned safely'
 $legacy6=Join-Path $install 'app-0.6.0'
 foreach($dir in @($legacy,$legacy5,$legacy6)){
  New-Item -ItemType Directory -Path $dir | Out-Null
  foreach($n in $files){Set-Content -LiteralPath (Join-Path $dir $n) -Value 'isolated previous fixture' -Encoding ascii}
  Set-Content -LiteralPath (Join-Path $dir '.inspection-files') -Value $files -Encoding ascii
 }
 New-Item -Path $key -Force | Out-Null
 New-ItemProperty -LiteralPath $key -Name 'DisplayVersion' -Value '0.6.0' -Force | Out-Null
 New-ItemProperty -LiteralPath $key -Name 'InstallLocation' -Value $install -Force | Out-Null
 New-ItemProperty -LiteralPath $key -Name 'PreviousLegacy' -Value '0.4.0;0.5.0' -Force | Out-Null
 New-ItemProperty -LiteralPath $key -Name 'SystemComponent' -Value 1 -PropertyType DWord -Force | Out-Null
 Install-QA
 Check ((Get-ItemProperty -LiteralPath $key).PreviousLegacy -eq '0.4.0;0.5.0;0.6.0') 'Three legacy versions not recorded'
 Uninstall-QA $true
 Check (!(Test-Path -LiteralPath $legacy) -and !(Test-Path -LiteralPath $legacy5) -and !(Test-Path -LiteralPath $legacy6)) 'Old owned versions remained'
 Check (($sha -eq (Get-FileHash -LiteralPath $file -Algorithm SHA256).Hash) -and ($before -eq (Get-FileHash -LiteralPath $history -Algorithm SHA256).Hash)) '0.6 upgrade changed workspace'
 Write-Output 'PASS: 0.6 upgrade preserves workspace and all owned prior versions cleaned safely'
 New-Item -ItemType Directory -Path $legacy | Out-Null
 $unrecognized=Join-Path $legacy 'unknown-preserve.txt'
 Set-Content -LiteralPath $unrecognized -Value 'unowned data' -Encoding ascii
 New-Item -Path $key -Force|Out-Null
 New-ItemProperty -LiteralPath $key -Name 'DisplayVersion' -Value '0.4.0' -Force | Out-Null
 New-ItemProperty -LiteralPath $key -Name 'InstallLocation' -Value $install -Force | Out-Null
 New-ItemProperty -LiteralPath $key -Name 'SystemComponent' -Value 1 -PropertyType DWord -Force | Out-Null
 New-Item -ItemType Directory -Path (Split-Path -Parent $desk) -Force | Out-Null
 $different=Join-Path $env:WINDIR 'notepad.exe'
 $link=$wsh.CreateShortcut($fixture); $link.TargetPath=$different;$link.Save(); Copy-Item -LiteralPath $fixture -Destination $desk
 Install-QA
 Copy-Item -LiteralPath $desk -Destination $fixture -Force
 Check ($wsh.CreateShortcut($fixture).TargetPath -eq $different) 'Installer overwrote an unrelated desktop shortcut'
 Uninstall-QA $true
 Check (Test-Path -LiteralPath $desk) 'Uninstaller removed an unrelated desktop shortcut'
 Check (Test-Path -LiteralPath $unrecognized) 'Uninstaller removed unrecognized old files'
 Write-Output 'PASS: damaged legacy receipt does not block new uninstall or delete unrecognized files'

} finally {
 if(Test-Path -LiteralPath $key){Remove-Item -LiteralPath $key -Recurse -Force}
 if(Test-Path -LiteralPath $lab){
  $actual=(Resolve-Path -LiteralPath $lab).Path
  if($actual.StartsWith($dist+'\release-qa-', [StringComparison]::OrdinalIgnoreCase)){Remove-Item -LiteralPath $actual -Recurse -Force}
 }
}
