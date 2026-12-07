param([switch]$BuildOnly)
$ErrorActionPreference='Stop'
try{
    $out=Join-Path $PSScriptRoot '.source-ui'
    & (Join-Path $PSScriptRoot 'Build.ps1') -OutDir $out | Out-Null
    if(-not $BuildOnly){Start-Process -FilePath (Join-Path $out 'GTA_VI_Button_Icons_Installer.exe')}
}catch{Write-Host $_.Exception.Message -ForegroundColor Red;Read-Host 'Press Enter to close' | Out-Null;exit 1}
