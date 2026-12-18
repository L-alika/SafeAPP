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
$nsisArgs=@('/V2','/INPUTCHARSET','UTF8')
$defines=@()
if($QA){
 if($QaRegistry -notmatch '^Software\\Microsoft\\Windows\\CurrentVersion\\Uninstall\\ServerInspection\.QA_([a-f0-9]{32})$' -or !$QaOutput){throw 'Invalid QA package scope'}
 $qaId=$Matches[1]
 $qaParent=(Resolve-Path -LiteralPath (Split-Path -Parent $QaOutput)).Path
 if($qaParent -ne (Join-Path $dist ('release-qa-'+$qaId))){throw 'QA package directory is not isolated'}
 $guard=Join-Path $qaParent 'native-install-guard.exe'
 $defines=@('/define:QA')
 $qaApp=Join-Path $qaParent 'qa-native-app.exe'
 $nativeArgs=@('/nologo','/optimize+','/target:winexe','/platform:x64','/codepage:65001','/r:System.Windows.Forms.dll','/r:System.Drawing.dll','/r:System.Net.Http.dll','/r:System.Web.Extensions.dll','/main:DesktopEntry',('/win32manifest:'+(Join-Path $PSScriptRoot 'compat.manifest')),('/win32icon:'+(Join-Path $PSScriptRoot 'inspection.ico')),('/out:'+$qaApp))
 $source=@('DesktopEntry.cs','DesktopEngine.cs','DesktopForm.cs','DesktopViews.cs','OperationsDialog.cs') | ForEach-Object { Join-Path $PSScriptRoot $_ }
 & (Join-Path $fw 'csc.exe') @nativeArgs @source
 if($LASTEXITCODE){throw 'QA native client build failed'}
 $nsisArgs+=@('/DQA',('/DREGKEY='+$QaRegistry),('/DSETUPOUT='+$QaOutput),('/DGUARD_FILE='+$guard),('/DAPP_FILE='+$qaApp))
}
& (Join-Path $fw 'csc.exe') '/nologo' '/optimize+' '/target:exe' '/codepage:65001' '/platform:x64' '/r:System.Windows.Forms.dll' @defines ('/out:'+$guard) (Join-Path $PSScriptRoot 'InstallGuard.cs') (Join-Path $PSScriptRoot 'PayloadFiles.cs') (Join-Path $PSScriptRoot 'WorkspaceCleanup.cs')
if($LASTEXITCODE){throw 'Setup guard build failed'}
& $nsis @nsisArgs (Join-Path $PSScriptRoot 'release.nsi')
if($LASTEXITCODE){throw 'NSIS build failed'}
if(!$QA){
 $release='ServerInspection.exe','ServerInspection-Setup-x64.exe'
 $hashes=$release|ForEach-Object{(Get-FileHash -LiteralPath (Join-Path $dist $_) -Algorithm SHA256).Hash.ToLower()+'  '+$_}
 Set-Content -LiteralPath (Join-Path $dist 'SHA256SUMS.txt') -Value $hashes -Encoding ascii
 Get-Content -LiteralPath (Join-Path $dist 'SHA256SUMS.txt')
}
