$ErrorActionPreference='Stop'
$project=Split-Path -Parent $PSScriptRoot
$dist=Join-Path $project 'dist'
$null=New-Item -ItemType Directory -Path $dist -Force
function Get-VerifiedFile([string]$Destination,[string]$Expected,[string[]]$Sources,[long]$Limit) {
 if(Test-Path -LiteralPath $Destination){
  if((Get-FileHash -LiteralPath $Destination -Algorithm SHA256).Hash -eq $Expected){return}
  throw "Existing file has an unexpected SHA-256: $Destination"
 }
 $staged=$Destination+'.download-'+[Guid]::NewGuid().ToString('N')
 try{
  foreach($source in $Sources){
   & curl.exe --fail --silent --show-error --location --proto '=https' --proto-redir '=https' --max-time 120 --max-filesize $Limit --output $staged $source
   if($LASTEXITCODE){continue}
   if((Get-FileHash -LiteralPath $staged -Algorithm SHA256).Hash -ne $Expected){throw 'Supplier file failed verification'}
   Move-Item -LiteralPath $staged -Destination $Destination
   return
  }
  throw "Could not download and verify $Destination"
 } finally {
  if(Test-Path -LiteralPath $staged -PathType Leaf){Remove-Item -LiteralPath $staged}
 }
}
Get-VerifiedFile (Join-Path $dist 'node-v24.24.0-win-x64.stage') '48D1892809AC34D21AED7B21B3FBF6D6A4273B34A6637215E02F2D8FCEFCB38E' @('https://nodejs.org/dist/v24.24.0/win-x64/node.exe') 120000000
Get-VerifiedFile (Join-Path $dist 'nsis-3.13.zip') 'BA63DFFC4410EE89193E1CB5A41989991BD77C61068DA17E3156D136B7B0B3D8' @('https://downloads.sourceforge.net/project/nsis/NSIS%203/3.13/nsis-3.13.zip','https://github.com/tauri-apps/binary-releases/releases/download/nsis-3.13/nsis-3.13.zip') 12000000
Write-Output 'Pinned Node.js and NSIS downloads verified.'
