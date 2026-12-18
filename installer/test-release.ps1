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
 Check ($data.DisplayVersion -eq '0.6.3') 'Wrong registered version'
 Check ($data.InstallLocation -eq $install) 'Wrong registered destination'
 Check ($data.UninstallString -eq ('"'+(Join-Path $install 'Uninstall.exe')+'"')) 'Apps uninstall command points elsewhere'
 Check ($data.QuietUninstallString -eq ($data.UninstallString+' /S')) 'Quiet uninstall command changed'
 Check ($data.Publisher -and $data.DisplayName -and $data.InstallDate -match '^\d{8}$' -and $data.URLInfoAbout -and $data.HelpLink -and $data.NoModify -eq 1 -and $data.NoRepair -eq 1) 'Windows Apps metadata incomplete'
 $unLink=Join-Path $install 'Test-Shortcuts\Start\卸载巡航.lnk'
 Check (Test-Path -LiteralPath $unLink) 'Start menu uninstall shortcut missing'
 Check ($data.UninstallShortcut -eq $unLink) 'Incorrect uninstall shortcut registration'
 $linkCopy=Join-Path $lab 'uninstall-link-check.lnk';Copy-Item -LiteralPath $unLink -Destination $linkCopy -Force
 $checker=New-Object -ComObject WScript.Shell
 Check ($checker.CreateShortcut($linkCopy).TargetPath -eq (Join-Path $install 'Uninstall.exe')) 'Uninstall shortcut target is not registered Uninstall.exe'
 Remove-Item -LiteralPath $linkCopy -Force
 Check (Test-Path -LiteralPath (Join-Path $install 'app-0.6.3\ServerInspection.exe')) 'Native app missing'
 Check (Test-Path -LiteralPath (Join-Path $install 'app-0.6.3\.inspection-files')) 'Install receipt missing'
 Check (Test-Path -LiteralPath (Join-Path $install 'Test-Shortcuts\Start\巡航服务器巡检.lnk')) 'Start Menu shortcut missing'
}
function Uninstall-QA([bool]$mustRemove,[bool]$clearData=$false,[bool]$keepUninstallLink=$false){
 $data=Get-ItemProperty -LiteralPath $key
 $stub=$data.UninstallString.Trim('"')
 Check ($stub -eq (Join-Path $install 'Uninstall.exe')) 'Unexpected uninstall program; refusing to run'
 $args=if($clearData){'/S /QA-DELETE-WORKSPACE'}else{'/S'}
 $p=Start-Process -FilePath $stub -ArgumentList $args -WindowStyle Hidden -PassThru
 if(!$p.WaitForExit(35000)){$p.Kill();throw 'Uninstaller stub timed out'}
 if($mustRemove){
  for($i=0;$i -lt 120 -and (Test-Path -LiteralPath $key);$i++){Start-Sleep -Milliseconds 175}
  Check (!(Test-Path -LiteralPath $key)) 'Windows Apps registration was not removed by its registered uninstaller'
  Check (!(Test-Path -LiteralPath (Join-Path $install 'app-0.6.3\ServerInspection.exe'))) 'App files still installed'
  Check (!(Test-Path -LiteralPath (Join-Path $install 'Test-Shortcuts\Start\巡航服务器巡检.lnk'))) 'Shortcut still exists'
  Check ((Test-Path -LiteralPath (Join-Path $install 'Test-Shortcuts\Start\卸载巡航.lnk')) -eq $keepUninstallLink) 'Uninstall shortcut ownership handling failed'
 }else {
  Start-Sleep -Seconds 4
  Check (Test-Path -LiteralPath $key) 'Uninstaller removed registration while files were in use'
  Check (Test-Path -LiteralPath (Join-Path $install 'app-0.6.3\ServerInspection.exe')) 'Uninstaller partially removed app while runtime was locked'
 }
}
try {
 & (Join-Path $PSScriptRoot 'build-release.ps1') -SkipPortable -QA -QaRegistry $rk -QaOutput $package
 Install-QA
 $native=Join-Path $install 'app-0.6.3\ServerInspection.exe';$nativeLab=Join-Path $lab ('native-test-installed-'+$id)
 $p=Start-Process -FilePath $native -ArgumentList @('--native-smoke',$nativeLab) -WindowStyle Hidden -PassThru
 if(!$p.WaitForExit(65000)){$p.Kill();throw 'Installed native workspace test timed out'}
 $console=Join-Path $nativeLab 'native-smoke.txt';if(Test-Path -LiteralPath $console){Get-Content -LiteralPath $console}
 Check ($p.ExitCode -eq 0 -and (Test-Path -LiteralPath $console)) 'Installed native workbench failed'
 foreach($dpi in @(96,120,144,192)){
  $dpiLab=Join-Path $lab ('native-layout-'+$dpi+'-'+$id)
  $proc=Start-Process -FilePath $native -ArgumentList @('--native-layout-smoke',('"'+$dpiLab+'"'),[string]$dpi) -WindowStyle Hidden -PassThru
  if(!$proc.WaitForExit(60000)){$proc.Kill();throw "Native layout smoke $dpi DPI timeout"}
  $text=Join-Path $dpiLab 'native-layout-smoke.txt'
  if(Test-Path -LiteralPath $text){Get-Content -LiteralPath $text}
  Check ($proc.ExitCode -eq 0 -and (Test-Path -LiteralPath $text) -and (Get-Content -LiteralPath $text -Raw).StartsWith('PASS:')) "Installed native layout failed at $dpi DPI"
 }
 $work=Join-Path $install 'workspace'
 Check (!(Test-Path -LiteralPath (Join-Path $work 'data\demo.sqlite'))) 'Demo store should not be created'
 $history=Join-Path $work 'data\inspection.sqlite'
 Check (Test-Path -LiteralPath $history) 'Workspace database missing'
 $file=Join-Path $work 'config.local.json'
 Set-Content -LiteralPath $file -Value '{"targets":[]}' -Encoding ascii
 $sha=(Get-FileHash -LiteralPath $file -Algorithm SHA256).Hash
 $before=(Get-FileHash -LiteralPath $history -Algorithm SHA256).Hash
 $lock=[IO.File]::Open((Join-Path $install 'app-0.6.3\node.exe'),[IO.FileMode]::Open,[IO.FileAccess]::Read,[IO.FileShare]::None)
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
 $legacy61=Join-Path $install 'app-0.6.1'
 foreach($dir in @($legacy,$legacy5,$legacy6,$legacy61)){
  New-Item -ItemType Directory -Path $dir | Out-Null
  foreach($n in $files){Set-Content -LiteralPath (Join-Path $dir $n) -Value 'isolated previous fixture' -Encoding ascii}
  Set-Content -LiteralPath (Join-Path $dir '.inspection-files') -Value $files -Encoding ascii
 }
 New-Item -Path $key -Force | Out-Null
 New-ItemProperty -LiteralPath $key -Name 'DisplayVersion' -Value '0.6.1' -Force | Out-Null
 New-ItemProperty -LiteralPath $key -Name 'InstallLocation' -Value $install -Force | Out-Null
 New-ItemProperty -LiteralPath $key -Name 'PreviousLegacy' -Value '0.4.0;0.5.0;0.6.0' -Force | Out-Null
 New-ItemProperty -LiteralPath $key -Name 'SystemComponent' -Value 1 -PropertyType DWord -Force | Out-Null
 Install-QA
 Check ((Get-ItemProperty -LiteralPath $key).PreviousLegacy -eq '0.4.0;0.5.0;0.6.0;0.6.1') 'Four legacy versions not recorded'
 Uninstall-QA $true
 Check (!(Test-Path -LiteralPath $legacy) -and !(Test-Path -LiteralPath $legacy5) -and !(Test-Path -LiteralPath $legacy6) -and !(Test-Path -LiteralPath $legacy61)) 'Old owned versions remained'
 Check (($sha -eq (Get-FileHash -LiteralPath $file -Algorithm SHA256).Hash) -and ($before -eq (Get-FileHash -LiteralPath $history -Algorithm SHA256).Hash)) '0.6.1 upgrade changed workspace'
 Write-Output 'PASS: 0.6.1 upgrade records and cleans all owned previous versions'
 # Actual previous release is 0.6.2: its owned executable and shortcut must migrate.
 $legacy62=Join-Path $install 'app-0.6.2'
 New-Item -ItemType Directory -Path $legacy62 | Out-Null
 foreach($n in $files){Set-Content -LiteralPath (Join-Path $legacy62 $n) -Value 'isolated previous fixture' -Encoding ascii}
 Set-Content -LiteralPath (Join-Path $legacy62 '.inspection-files') -Value $files -Encoding ascii
 New-Item -Path $key -Force | Out-Null
 New-ItemProperty -LiteralPath $key -Name 'DisplayVersion' -Value '0.6.2' -Force | Out-Null
 New-ItemProperty -LiteralPath $key -Name 'InstallLocation' -Value $install -Force | Out-Null
 New-ItemProperty -LiteralPath $key -Name 'SystemComponent' -Value 1 -PropertyType DWord -Force | Out-Null
 New-Item -ItemType Directory -Path (Split-Path -Parent $desk) -Force | Out-Null
 $shortcut=$wsh.CreateShortcut($fixture);$shortcut.TargetPath=Join-Path $legacy62 'ServerInspection.exe';$shortcut.Save();Copy-Item -LiteralPath $fixture -Destination $desk -Force
 Install-QA
 Check ((Get-ItemProperty -LiteralPath $key).PreviousLegacy -eq '0.6.2') '0.6.2 upgrade was not recorded'
 Copy-Item -LiteralPath $desk -Destination $fixture -Force
 Check ($wsh.CreateShortcut($fixture).TargetPath -eq (Join-Path $install 'app-0.6.3\ServerInspection.exe')) '0.6.2 desktop shortcut not upgraded'
 Uninstall-QA $true
 Check (!(Test-Path -LiteralPath $legacy62)) '0.6.2 owned files remained'
 Check (($sha -eq (Get-FileHash -LiteralPath $file -Algorithm SHA256).Hash) -and ($before -eq (Get-FileHash -LiteralPath $history -Algorithm SHA256).Hash)) '0.6.2 upgrade changed workspace'
 Write-Output 'PASS: 0.6.2 upgrade preserves workspace and upgrades desktop shortcut'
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
 # Deliberate data deletion is exercised only through isolated QA installer / registry.
 Install-QA
 $outside=Join-Path $lab 'outside-workspace';New-Item -ItemType Directory -Path $outside | Out-Null
 $outsideFile=Join-Path $outside 'do-not-delete.txt';Set-Content -LiteralPath $outsideFile -Value 'external sentinel' -Encoding ascii
 $manual=Join-Path $work 'manual-report.txt';Set-Content -LiteralPath $manual -Value 'manual report sentinel' -Encoding ascii
 $other=Join-Path $work 'other-files';New-Item -ItemType Directory -Path $other | Out-Null
 $otherFile=Join-Path $other 'keep.txt';Set-Content -LiteralPath $otherFile -Value 'unknown directory sentinel' -Encoding ascii
 $db=Join-Path $work 'data';foreach($n in 'analysis.sqlite','inspection.sqlite-wal','inspection.sqlite-shm','inspection.sqlite-journal','inventory.json','notification-settings.json','model-settings.enc','analysis-policy.json'){Set-Content -LiteralPath (Join-Path $db $n) -Value 'isolated data fixture' -Encoding ascii}
 $lock=[IO.File]::Open($history,[IO.FileMode]::Open,[IO.FileAccess]::Read,[IO.FileShare]::None)
 try{Uninstall-QA $false $true;Check (Test-Path -LiteralPath $file) 'Locked database caused partial deletion'}finally{$lock.Dispose()}
 $hard=Join-Path $db 'analysis.sqlite-journal'
 if(Test-Path -LiteralPath $hard){Remove-Item -LiteralPath $hard -Force}
 New-Item -ItemType HardLink -Path $hard -Target $outsideFile | Out-Null
 try{Uninstall-QA $false $true;Check ((Test-Path -LiteralPath $file) -and (Test-Path -LiteralPath $hard) -and (Test-Path -LiteralPath $outsideFile)) 'Hard link detection failed'}finally{Remove-Item -LiteralPath $hard -Force}
 $junction=Join-Path $work 'linked-folder'
 New-Item -ItemType Junction -Path $junction -Target $outside | Out-Null
 try{Uninstall-QA $false $true;Check ((Test-Path -LiteralPath $file) -and (Test-Path -LiteralPath $outsideFile)) 'Junction detection failed'}finally{[IO.Directory]::Delete($junction,$false)}
 $readOnly=Join-Path $db 'inventory.json'
 [IO.File]::SetAttributes($readOnly,[IO.FileAttributes]::ReadOnly)
 try{Uninstall-QA $false $true;Check (Test-Path -LiteralPath $file) 'Readonly data caused partial deletion'}finally{[IO.File]::SetAttributes($readOnly,[IO.FileAttributes]::Normal)}
 $unrelatedUninstall=Join-Path $install 'Test-Shortcuts\Start\卸载巡航.lnk'
 $link=$wsh.CreateShortcut($fixture);$link.TargetPath=$different;$link.Save()
 Copy-Item -LiteralPath $fixture -Destination $unrelatedUninstall -Force
 Uninstall-QA $true $true $true
 Copy-Item -LiteralPath $unrelatedUninstall -Destination $fixture -Force
 Check ($wsh.CreateShortcut($fixture).TargetPath -eq $different) 'User-replaced uninstall shortcut was removed or changed'
 foreach($n in 'config.local.json','config.example.json'){Check (!(Test-Path -LiteralPath (Join-Path $work $n))) ('Known workspace configuration survived: '+$n)}
 foreach($n in 'inspection.sqlite','analysis.sqlite','inspection.sqlite-wal','inspection.sqlite-shm','inspection.sqlite-journal','inventory.json','notification-settings.json','model-settings.enc','analysis-policy.json'){Check (!(Test-Path -LiteralPath (Join-Path $db $n))) ('Known data file survived: '+$n)}
 Check ((Test-Path -LiteralPath $manual) -and (Test-Path -LiteralPath $otherFile) -and (Test-Path -LiteralPath $outsideFile)) 'Unrecognized or external file was removed'
 Write-Output 'PASS: explicit QA data cleanup, locked/read-only/hard-link/junction preflight denial, owned data deleted and unknown/manual/external files preserved'

} finally {
 if(Test-Path -LiteralPath $key){Remove-Item -LiteralPath $key -Recurse -Force}
 if(Test-Path -LiteralPath $lab){
  $actual=(Resolve-Path -LiteralPath $lab).Path
  if($actual.StartsWith($dist+'\release-qa-', [StringComparison]::OrdinalIgnoreCase)){Remove-Item -LiteralPath $actual -Recurse -Force}
 }
}
