$ErrorActionPreference='Stop'
Add-Type -AssemblyName System.Drawing
Add-Type -AssemblyName System.IO.Compression.FileSystem
[Reflection.Assembly]::Load([IO.File]::ReadAllBytes((Join-Path $PSScriptRoot 'payload\KeyboardArt.dll'))) | Out-Null
$root=Join-Path $PSScriptRoot ('keyboard-tests\native-'+[guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $root -Force | Out-Null
$zip=[IO.Compression.ZipFile]::OpenRead((Join-Path (Split-Path -Parent $PSScriptRoot) 'CNF\larp.zip'))
try{[IO.Compression.ZipFileExtensions]::ExtractToFile($zip.GetEntry('bindings.ini'),(Join-Path $root 'bindings.ini'))}finally{$zip.Dispose()}
function Check([bool]$value,[string]$message){if(-not $value){throw $message}}
$file=Join-Path $root 'bindings.ini'
$p=[GtaKeyboard.Keyboard]::ReadNative((Join-Path $root 'bin\larp.exe'),$root,'')
Check ($p.inputSchema -eq 'native-bindings' -and $p.controlsPath -eq $file) 'Native profile did not select bindings.ini.'
Check ($p.icons['30'].Count -eq 1 -and $p.icons['30'][0] -eq 'Enter' -and $p.icons['16'] -contains 'Shift') 'Native sprint click was incorrectly labelled as A.'
Check ($p.icons['34'].Count -eq 1 -and $p.icons['34'][0] -eq 'Tab' -and $p.icons['36'].Count -eq 1 -and $p.icons['36'][0] -eq 'Q') 'Unbound side mouse buttons were invented.'
Check ($p.icons['7'].Count -eq 1 -and $p.icons['7'][0] -eq 'Right' -and $p.icons['38'].Count -eq 1 -and $p.icons['38'][0] -eq 'Esc') 'Enhanced-only E, numeric D-pad or P/M bindings leaked into native profile.'
Check ($p.icons['25'][0] -eq 'Mouse3' -and $p.icons['35'][0] -eq 'Mouse2' -and $p.icons['37'][0] -eq 'Mouse1') 'Native mouse defaults do not match supplied release.'
$art=[GtaKeyboard.Keyboard]::Generate($p,(Join-Path $PSScriptRoot 'assets\kenney-input-prompts.zip'))
Check ($art.pack.Length -gt 1000) 'Native icon generation failed.'
$custom=Join-Path $root 'custom.ini'
[IO.File]::WriteAllText($custom,"A = Enter`nA = 0x20`nLB = Mouse4`nRB = Mouse5`nDpadUp = WheelUp`nDpadDown = 0x0F`nSprint = Shift`nSprintMode = tapa`n")
$p=[GtaKeyboard.Keyboard]::Native($custom)
Check ($p.icons['30'] -contains 'Space' -and $p.icons['30'] -contains 'Shift' -and $p.icons['34'][0] -eq 'Mouse4' -and $p.icons['36'][0] -eq 'Mouse5' -and $p.icons['4'][0] -eq 'WheelUp' -and $p.icons['5'][0] -eq 'WheelDown') 'Repeated bindings, sprint aliases or wheel/side-button assignments were not respected.'
[void][GtaKeyboard.Keyboard]::Generate($p,(Join-Path $PSScriptRoot 'assets\kenney-input-prompts.zip'))
foreach($invalid in @('A = MMB','UnknownAction = W','NativeAim = maybe','Sensitivity = NaN')){
    [IO.File]::WriteAllText($custom,$invalid);$rejected=$false
    try{[void][GtaKeyboard.Keyboard]::Native($custom)}catch{$rejected=$true}
    Check $rejected ('Accepted bindings the native engine rejects: '+$invalid)
}
$before=(Get-FileHash -LiteralPath $file).Hash
[void][GtaKeyboard.Keyboard]::Native($file)
Check ((Get-FileHash -LiteralPath $file).Hash -eq $before) 'The icon reader changed input settings.'
'PASS: native defaults, sprint modes, unbound side buttons, repeated bindings, wheel artwork, invalid-input rejection and read-only parsing.'
