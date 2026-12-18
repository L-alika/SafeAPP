param([switch]$PortableOnly)
$ErrorActionPreference='Stop'
$root=Split-Path -Parent $PSScriptRoot
$dist=Join-Path $root 'dist'
$null=New-Item -ItemType Directory -Path $dist -Force
$csc=Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if(!(Test-Path -LiteralPath $csc)){throw '.NET Framework C# compiler unavailable'}
$node=Join-Path $dist 'node-v24.24.0-win-x64.stage'
if(!(Test-Path -LiteralPath $node) -or (Get-FileHash -LiteralPath $node -Algorithm SHA256).Hash -ne '48D1892809AC34D21AED7B21B3FBF6D6A4273B34A6637215E02F2D8FCEFCB38E'){throw 'The pinned official Node.js 24.24.0 Windows x64 runtime is required.'}
$native=Join-Path $dist 'native-app.exe'
$base=@('/nologo','/optimize+','/target:winexe','/platform:x64','/codepage:65001','/r:System.Windows.Forms.dll','/r:System.Drawing.dll','/r:System.Net.Http.dll','/r:System.Web.Extensions.dll','/main:DesktopEntry',('/win32manifest:'+(Join-Path $PSScriptRoot 'compat.manifest')),('/win32icon:'+(Join-Path $PSScriptRoot 'inspection.ico')))
$source=@('DesktopEntry.cs','DesktopEngine.cs','DesktopForm.cs','DesktopViews.cs','OperationsDialog.cs') | ForEach-Object { Join-Path $PSScriptRoot $_ }
& $csc @base ('/out:'+$native) @source
if($LASTEXITCODE){throw 'Native client build failed'}
Add-Type -AssemblyName System.IO.Compression,System.IO.Compression.FileSystem
$payload=Join-Path $dist 'app-payload.zip'
$archive=[IO.Compression.ZipFile]::Open($payload,[IO.Compression.ZipArchiveMode]::Update)
try {
 foreach($old in @($archive.Entries)){$old.Delete()}
 foreach($dir in 'src','web','linux-agent'){
  Get-ChildItem -LiteralPath (Join-Path $root $dir) -File |
   Where-Object Name -ne 'test-agent.py' |
   ForEach-Object { [IO.Compression.ZipFileExtensions]::CreateEntryFromFile($archive,$_.FullName,($dir+'/'+$_.Name),[IO.Compression.CompressionLevel]::Optimal)|Out-Null }
 }
 foreach($name in 'README.md','config.example.json','fleet-template.csv','notifications.example.json'){
  [IO.Compression.ZipFileExtensions]::CreateEntryFromFile($archive,(Join-Path $root $name),$name)|Out-Null
 }
 [IO.Compression.ZipFileExtensions]::CreateEntryFromFile($archive,(Join-Path $PSScriptRoot 'NODE-LICENSE.txt'),'NODE-LICENSE.txt')|Out-Null
 [IO.Compression.ZipFileExtensions]::CreateEntryFromFile($archive,$native,'ServerInspection.exe')|Out-Null
} finally {$archive.Dispose()}
$portable=Join-Path $dist 'ServerInspection.exe'
$args=@($base)+@('/define:PORTABLE','/r:System.IO.Compression.dll',('/out:'+$portable),('/resource:'+$payload+',app.zip'),('/resource:'+$node+',node.runtime'))
& $csc @args @source (Join-Path $PSScriptRoot 'PortablePayload.cs') (Join-Path $PSScriptRoot 'PayloadFiles.cs')
if($LASTEXITCODE){throw 'Portable client build failed'}
Get-Item -LiteralPath $portable | Select-Object FullName,Length
