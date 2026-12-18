# This test uses the real release executable and real per-user Windows registration.
# It is intentionally restricted to a disposable GitHub-hosted Windows runner.
$ErrorActionPreference='Stop'
if($env:GITHUB_ACTIONS -cne 'true' -or $env:RUNNER_OS -cne 'Windows' -or $env:RUNNER_ENVIRONMENT -cne 'github-hosted' -or [String]::IsNullOrWhiteSpace($env:RUNNER_TEMP)){
 throw 'Production lifecycle test is restricted to a disposable GitHub-hosted Windows runner.'
}
$key='HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\ServerInspection.Desktop'
if(Test-Path -LiteralPath $key){throw 'Existing product registration; refusing production test.'}
$root=Split-Path -Parent $PSScriptRoot
$setup=Join-Path $root 'dist\ServerInspection-Setup-x64.exe'
$version=(Get-Content -LiteralPath (Join-Path $root 'package.json') -Raw | ConvertFrom-Json).version
$temp=(Resolve-Path -LiteralPath $env:RUNNER_TEMP).Path
$lab=Join-Path $temp ('safeapp-prod-'+[Guid]::NewGuid().ToString('N'))
$install=Join-Path $lab 'ServerInspection'
$programs=[Environment]::GetFolderPath([Environment+SpecialFolder]::Programs)
$menu=Join-Path $programs '巡航'
if(Test-Path -LiteralPath $menu){throw 'Existing product Start Menu folder; refusing production test.'}
function Check($condition,[string]$message){if(!$condition){throw $message}}
function Run-Installer([string]$file,[string]$arguments,[int]$timeout=90000){
 $p=Start-Process -FilePath $file -ArgumentList $arguments -WindowStyle Hidden -PassThru
 if(!$p.WaitForExit($timeout)){$p.Kill();throw ('Windows lifecycle command timed out: '+$file)}
 Check ($p.ExitCode -eq 0) ('Windows lifecycle command failed: '+$p.ExitCode)
}
New-Item -ItemType Directory -Path $lab | Out-Null
$success=$false
try{
 Run-Installer $setup ('/S /D='+$install)
 Check (Test-Path -LiteralPath $key) 'Real Installed Apps entry was not created.'
 $entry=Get-ItemProperty -LiteralPath $key
 $uninstall=Join-Path $install 'Uninstall.exe'
 Check ($entry.DisplayVersion -eq $version) 'Real registration version mismatched'
 Check ($entry.InstallLocation -eq $install) 'Real registration installation path mismatched'
 Check ($entry.UninstallString -eq ('"'+$uninstall+'"')) 'Real Windows uninstall entry not registered correctly'
 Check ($entry.QuietUninstallString -eq ('"'+$uninstall+'" /S')) 'Quiet Windows uninstall command is wrong'
 Check ($entry.DisplayName -and $entry.Publisher -and $entry.DisplayIcon -and ($entry.InstallDate -match '^\d{8}$') -and $entry.EstimatedSize -gt 0 -and $entry.URLInfoAbout -and $entry.HelpLink -and $entry.Comments -and $entry.Readme -and $entry.InstallSource -and $entry.NoModify -eq 1 -and $entry.NoRepair -eq 1 -and $entry.Language -eq 2052) 'Installed apps metadata incomplete'
 Check (Test-Path -LiteralPath $entry.DisplayIcon) 'Real Installed Apps icon target missing'
 $app=Join-Path $install ('app-'+$version+'\ServerInspection.exe')
 Check (Test-Path -LiteralPath $app) 'Installed native executable missing'
 $nativeLab=Join-Path $lab ('native-test-prod-'+[Guid]::NewGuid().ToString('N'))
 Run-Installer $app ('--native-smoke "'+$nativeLab+'"') 90000
 $smoke=Join-Path $nativeLab 'native-smoke.txt'
 Check (Test-Path -LiteralPath $smoke) 'Real installed native executable did not produce smoke output'
 Check ((Get-Content -LiteralPath $smoke -Raw).StartsWith('PASS:')) 'Real installed native application smoke failed'
 $link=Join-Path $menu '卸载巡航.lnk'
 Check (Test-Path -LiteralPath $link) 'Real Start Menu uninstall shortcut missing'
 Check ($entry.UninstallShortcut -eq $link) 'Registered Start Menu uninstall shortcut differs'
 # WScript.Shell may fail opening Unicode shortcut paths on non-Chinese runners.
 $linkCopy=Join-Path $lab 'uninstall-shortcut.lnk'
 Copy-Item -LiteralPath $link -Destination $linkCopy
 $shell=New-Object -ComObject WScript.Shell
 Check ($shell.CreateShortcut($linkCopy).TargetPath -eq $uninstall) 'Real Start Menu uninstall target is wrong'
 $data=Join-Path $install 'workspace\data'
 $fixture=Join-Path $data 'inventory.json'
 $history=Join-Path $data 'inspection.sqlite'
 Check (Test-Path -LiteralPath $fixture) 'Native application did not persist isolated inventory'
 Check (Test-Path -LiteralPath $history) 'Native application did not create isolated history'
 $sha=(Get-FileHash -LiteralPath $fixture -Algorithm SHA256).Hash
 $historySha=(Get-FileHash -LiteralPath $history -Algorithm SHA256).Hash
 Run-Installer $uninstall '/S' 45000
 for($i=0;$i -lt 180 -and (Test-Path -LiteralPath $key);$i++){Start-Sleep -Milliseconds 200}
 Check (!(Test-Path -LiteralPath $key)) 'Real registered uninstaller did not remove Apps entry'
 Check (!(Test-Path -LiteralPath $app)) 'Real program executable survived uninstall'
 Check (!(Test-Path -LiteralPath $link)) 'Real Start Menu uninstall shortcut survived uninstall'
 Check (Test-Path -LiteralPath $fixture) 'Quiet production uninstall removed user data'
 Check ((Get-FileHash -LiteralPath $fixture -Algorithm SHA256).Hash -eq $sha) 'Quiet production uninstall changed user data'
 Check ((Get-FileHash -LiteralPath $history -Algorithm SHA256).Hash -eq $historySha) 'Quiet production uninstall changed history'
 Write-Output 'PASS: downloaded/real production installer, native WinForms launch, Windows registration, Start Menu uninstall, real silent uninstall and preserved test data'
 $success=$true
}finally{
 if($success -and (Test-Path -LiteralPath $lab)){
  $actual=(Resolve-Path -LiteralPath $lab).Path
  if($actual.StartsWith($temp+'\safeapp-prod-',[StringComparison]::OrdinalIgnoreCase)){
   Remove-Item -LiteralPath $actual -Recurse -Force
  }
 }
}
