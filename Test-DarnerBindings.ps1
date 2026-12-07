param([string]$WorkRoot=(Join-Path $PSScriptRoot 'keyboard-tests'),[string]$ShippedBindings='')
$ErrorActionPreference='Stop'
Add-Type -AssemblyName System.Drawing
Add-Type -AssemblyName System.IO.Compression.FileSystem
[Reflection.Assembly]::Load([IO.File]::ReadAllBytes((Join-Path $PSScriptRoot 'payload\KeyboardArt.dll'))) | Out-Null
$root=Join-Path ([IO.Path]::GetFullPath($WorkRoot)) ('darner-'+[guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $root -Force | Out-Null
$file=Join-Path $root 'bindings.ini'
if($ShippedBindings -and (Test-Path -LiteralPath $ShippedBindings -PathType Leaf)){
    Copy-Item -LiteralPath $ShippedBindings -Destination $file
}else{
    [IO.File]::WriteAllText($file,"Sensitivity = 0.135`nMoveUp = W`nMoveDown = S`nMoveLeft = A`nMoveRight = D`nRT = Mouse1`nLT = Mouse2`nA = Shift, Enter`nB = R, Backspace`nX = Space`nY = F`nLB = Tab`nRB = Q`nLS = Ctrl`nRS = Mouse3`nMenu = Esc`nView = V`nDpadUp = Up`nDpadDown = Down`nDpadLeft = Left`nDpadRight = Right`n")
}
function Check([bool]$value,[string]$message){if(-not $value){throw $message}}
$p=[GtaKeyboard.Keyboard]::ReadDarner((Join-Path $root 'darner.exe'),$root,'')
Check ($p.inputSchema -eq 'darner-bindings' -and $p.controlsPath -eq $file -and $p.enhanced) 'Darner profile did not select bindings.ini.'
Check ($p.icons['30'] -contains 'Shift' -and $p.icons['30'] -contains 'Enter' -and $p.icons['16'].Count -eq 1 -and $p.icons['16'][0] -eq 'Ctrl') 'Darner A / LS defaults do not match shipped bindings.ini.'
Check ($p.icons['34'].Count -eq 1 -and $p.icons['34'][0] -eq 'Tab' -and $p.icons['36'].Count -eq 1 -and $p.icons['36'][0] -eq 'Q') 'Unbound side mouse buttons were invented for Darner.'
Check ($p.icons['7'].Count -eq 1 -and $p.icons['7'][0] -eq 'Right' -and $p.icons['38'].Count -eq 1 -and $p.icons['38'][0] -eq 'Esc') 'Enhanced-only E, numeric D-pad or P/M bindings leaked into Darner profile.'
Check ($p.icons['25'][0] -eq 'Mouse3' -and $p.icons['35'][0] -eq 'Mouse2' -and $p.icons['37'][0] -eq 'Mouse1') 'Darner mouse defaults do not match shipped bindings.ini.'
Check ($p.icons['21'][0] -eq 'MouseMove') 'Darner right stick should include mouse look.'
$art=[GtaKeyboard.Keyboard]::Generate($p,(Join-Path $PSScriptRoot 'assets\kenney-input-prompts.zip'))
Check ($art.pack.Length -gt 1000) 'Darner icon generation failed.'
$custom=Join-Path $root 'custom.ini'
[IO.File]::WriteAllText($custom,"Sensitivity = 0.15`nDriverHandbrake = V`nA = Shift, Enter`nA = 0x20`nLB = Mouse4`nRB = Mouse5`nDpadUp = WheelUp`nDpadDown = 0x0F`nLookUp = I`nRT = Mouse1`nLT = Mouse2`n")
$p=[GtaKeyboard.Keyboard]::Darner($custom)
Check ($p.icons['30'] -contains 'Space' -and $p.icons['34'][0] -eq 'Mouse4' -and $p.icons['36'][0] -eq 'Mouse5' -and $p.icons['4'][0] -eq 'WheelUp' -and $p.icons['5'][0] -eq 'WheelDown' -and $p.icons['21'] -contains 'I' -and $p.rows['Driver Handbrake'] -eq 'V') 'Darner custom bindings, wheel, look keys or DriverHandbrake were not respected.'
[void][GtaKeyboard.Keyboard]::Generate($p,(Join-Path $PSScriptRoot 'assets\kenney-input-prompts.zip'))
foreach($invalid in @('A = MMB','UnknownAction = W','Sprint = Shift','SprintMode = click','NativeAim = 1','AimSensitivity = 0.2','DriverHandbrake = Shift','DriverHandbrake = Ctrl','DriverHandbrake = Mouse4','DriverHandbrake = WheelUp','DriverHandbrake = Space, V','Sensitivity = NaN','Sensitivity = 0')){
    [IO.File]::WriteAllText($custom,$invalid);$rejected=$false
    try{[void][GtaKeyboard.Keyboard]::Darner($custom)}catch{$rejected=$true}
    Check $rejected ('Accepted bindings Darner rejects: '+$invalid)
}
$missing=[GtaKeyboard.Keyboard]::ReadDarner((Join-Path $root 'darner.exe'),$root,(Join-Path $root 'does-not-exist.ini'))
Check (-not $missing.enhanced -and $missing.inputSchema -eq 'legacy') 'Missing explicit DARNER_MNK_BINDINGS should fall back safely.'
$before=(Get-FileHash -LiteralPath $file).Hash
[void][GtaKeyboard.Keyboard]::Darner($file)
Check ((Get-FileHash -LiteralPath $file).Hash -eq $before) 'The Darner icon reader changed input settings.'
'PASS: Darner defaults, DriverHandbrake, unbound side buttons, repeated bindings, wheel/look keys, Larp-only & invalid-input rejection, and read-only parsing.'
