param([switch]$SkipPortable,[switch]$QA,[string]$QaRegistry='', [string]$QaOutput='')
$ErrorActionPreference='Stop'
$root=Split-Path -Parent $PSScriptRoot
$dist=Join-Path $root 'dist'
$zip=Join-Path $dist 'nsis-3.13.zip'
$want='BA63DFFC4410EE89193E1CB5A41989991BD77C61068DA17E3156D136B7B0B3D8'
if(!(Test-Path -LiteralPath $zip) -or (Get-FileHash -LiteralPath $zip -Algorithm SHA256).Hash -ne $want){throw 'Official NSIS 3.13 portable ZIP with the pinned SHA-256 is required in dist.'}
$nsis=Join-Path $dist 'nsis-toolchain\nsis-3.13\makensis.exe'
if(!(Test-Path -LiteralPath $nsis)){Expand-Archive -LiteralPath $zip -DestinationPath (Join-Path $dist 'nsis-toolchain') -Force}
if(!$SkipPortable){& (Join-Path $PSScriptRoot 'build.ps1') -PortableOnly}
$fw=Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
$guard=Join-Path $dist 'native-install-guard.exe'
& (Join-Path $fw 'csc.exe') '/nologo' '/optimize+' '/target:exe' '/codepage:65001' '/platform:x64' ('/out:'+$guard) (Join-Path $PSScriptRoot 'InstallGuard.cs') (Join-Path $PSScriptRoot 'PayloadFiles.cs')
if($LASTEXITCODE){throw 'Setup guard build failed'}
$nsisArgs=@('/V2','/INPUTCHARSET','UTF8')
if($QA){
 if($QaRegistry -notmatch '^Software\\Microsoft\\Windows\\CurrentVersion\\Uninstall\\ServerInspection\.QA_[a-f0-9]+$' -or !$QaOutput){throw 'Invalid QA package scope'}
 $nsisArgs+=@('/DQA',('/DREGKEY='+$QaRegistry),('/DSETUPOUT='+$QaOutput))
}
& $nsis @nsisArgs (Join-Path $PSScriptRoot 'release.nsi')
if($LASTEXITCODE){throw 'NSIS build failed'}
if(!$QA){
 $release='ServerInspection.exe','ServerInspection-Setup-x64.exe'
 $hashes=$release|ForEach-Object{(Get-FileHash -LiteralPath (Join-Path $dist $_) -Algorithm SHA256).Hash.ToLower()+'  '+$_}
 Set-Content -LiteralPath (Join-Path $dist 'SHA256SUMS.txt') -Value $hashes -Encoding ascii
 Get-Content -LiteralPath (Join-Path $dist 'SHA256SUMS.txt')
}
