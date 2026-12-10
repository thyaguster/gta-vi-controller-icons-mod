param([string]$WorkRoot=(Join-Path $PSScriptRoot 'keyboard-tests'))
$ErrorActionPreference='Stop'
Add-Type -AssemblyName System.Drawing
Add-Type -AssemblyName System.IO.Compression
Add-Type -AssemblyName System.IO.Compression.FileSystem
[Reflection.Assembly]::Load([IO.File]::ReadAllBytes((Join-Path $PSScriptRoot 'payload\KeyboardArt.dll'))) | Out-Null
$root=Join-Path ([IO.Path]::GetFullPath($WorkRoot)) ([guid]::NewGuid().ToString('N'));$runtime=Join-Path $root 'runtime';$bin=Join-Path $runtime 'bin';New-Item -ItemType Directory -Force -Path $bin | Out-Null
$engine=Join-Path $bin 'larp.exe';$source=Join-Path $PSScriptRoot 'assets\kenney-input-prompts.zip'
function Check([bool]$value,[string]$message){if(-not $value){throw $message}}
$p=[GtaKeyboard.Keyboard]::Read($engine,$runtime,$false,'')
Check ($p.mode -eq 'Legacy' -and $p.icons['37'][0] -eq 'C' -and $p.icons['32'][0] -eq 'X') 'Legacy mapping changed.'
Write-Output 'PASS: old CNF detected as Legacy, without pretending to support mouse input'
$p=[GtaKeyboard.Keyboard]::Read($engine,$runtime,$true,'')
Check ($p.mode -eq 'PC' -and $p.icons['32'][0] -eq 'Space' -and $p.icons['33'][0] -eq 'F' -and $p.icons['37'][0] -eq 'Mouse1' -and $p.icons['35'][0] -eq 'Mouse2' -and $p.icons['26'][0] -eq 'MouseMove') 'PC defaults do not match the guide.'
Check ($p.icons['30'] -contains 'Shift' -and $p.icons['30'] -contains 'Enter') 'Contextual sprint/confirm aliases were lost.'
Write-Output 'PASS: documented PC mouse/keyboard defaults, including contextual alternate keys'
$ini=Join-Path $runtime 'controls.ini'
[IO.File]::WriteAllText($ini,"; custom controls`r`njump = J`r`nenter_vehicle = G`r`nmove_up = Z`r`nshoot_key = Mouse4`r`naim_key = Mouse5`r`nconfirm = Num2`r`nreload = none`r`ncancel = Delete`r`ncover = RIGHT_SHIFT`r`n",[Text.UTF8Encoding]::new($true))
$before=(Get-FileHash $ini).Hash
$p=[GtaKeyboard.Keyboard]::Read($engine,$runtime,$true,'')
Check ($p.controlsPath -eq $ini -and $p.controlsSha256 -ieq $before -and $p.icons['32'][0] -eq 'J' -and $p.icons['33'][0] -eq 'G' -and $p.icons['12'][0] -eq 'Z' -and $p.icons['37'][0] -eq 'Mouse4' -and $p.icons['35'][0] -eq 'Mouse5') 'Custom controls were not honored.'
Check ($p.icons['34'] -notcontains 'Mouse4' -and $p.icons['36'] -notcontains 'Mouse5' -and $p.icons['31'] -notcontains 'R' -and $p.icons['31'] -contains 'Delete' -and $p.icons['30'] -contains 'Num2') 'Claimed mouse keys / unbound action / extended keys mismatch.'
Write-Output 'PASS: custom INI, alternate keys, extended keys, unbound actions and mouse ownership'
$art=[GtaKeyboard.Keyboard]::Generate($p,$source);[IO.File]::WriteAllBytes((Join-Path $root 'custom.art'),$art.pack)
Check ($art.pack.Length -gt 1000 -and [Text.Encoding]::ASCII.GetString($art.pack,0,8) -eq 'GTAICN03') 'Custom native pack is missing.'
foreach($name in @('face','controls','all')){$bytes=[Convert]::FromBase64String($art.$name);Check ($bytes[0] -eq 137 -and $bytes[1] -eq 80) 'PNG preview missing.'}
Check ((Get-FileHash $ini).Hash -eq $before) 'Reading bindings changed controls.ini.'
Write-Output 'PASS: native artwork and matching previews generated without changing input settings'
$other=Join-Path $root 'explicit.ini';[IO.File]::WriteAllText($other,'jump=F2');$p=[GtaKeyboard.Keyboard]::Read($engine,$runtime,$true,$other)
Check ($p.controlsPath -eq $other -and $p.icons['32'][0] -eq 'F2') 'Explicit controls path precedence is wrong.'
Write-Output 'PASS: explicit controls.ini path precedence'
$defaults=[GtaKeyboard.Keyboard]::Pc('');$mouseOnly=[GtaKeyboard.Keyboard]::Pc('')
$mouseOnly.icons['25']=@('Mouse3');$mouseOnly.icons['34']=@('Mouse4');$mouseOnly.icons['36']=@('Mouse5')
$normalArt=[GtaKeyboard.Keyboard]::Generate($defaults,$source);$mouseArt=[GtaKeyboard.Keyboard]::Generate($mouseOnly,$source)
Check ($normalArt.sha256 -eq $mouseArt.sha256) 'Keyboard alternatives hid a bound middle/side mouse button.'
Check ($defaults.rows['Look Behind'].Contains('MMB (wheel click)') -and $defaults.rows['Weapon Wheel'].Contains('Mouse4 (Back)') -and $defaults.rows['Take Cover'].Contains('Mouse5 (Forward)')) 'Mouse-button legends are unclear.'
Write-Output 'PASS: default middle/back/forward bindings render mouse art instead of hiding behind C/Tab/Q'
$fingerprints=@()
foreach($key in @('Mouse3','Mouse4','Mouse5')){
    $profile=[GtaKeyboard.Keyboard]::Pc('');$profile.icons['32']=@($key)
    $generated=[GtaKeyboard.Keyboard]::Generate($profile,$source);$fingerprints+=@($generated.sha256)
    [IO.File]::WriteAllBytes((Join-Path $root ($key+'.art')),$generated.pack)
}
Check (@($fingerprints | Select-Object -Unique).Count -eq 3) 'Middle/back/forward icons are not distinct.'
Write-Output 'PASS: middle click, Mouse4 Back and Mouse5 Forward have distinct native artwork'
$remapped=Join-Path $root 'mouse-remapped.ini';[IO.File]::WriteAllText($remapped,"jump=MMB`r`nshoot_key=0x05`r`naim_key=XBUTTON2`r`n")
$profile=[GtaKeyboard.Keyboard]::Pc($remapped)
Check ($profile.icons['32'][0] -eq 'Mouse3' -and $profile.icons['25'] -notcontains 'Mouse3' -and $profile.icons['37'][0] -eq 'Mouse4' -and $profile.icons['35'][0] -eq 'Mouse5' -and $profile.icons['34'] -notcontains 'Mouse4' -and $profile.icons['36'] -notcontains 'Mouse5') 'Reassigned mouse buttons still appeared on their former default actions.'
Write-Output 'PASS: MMB/hex/XBUTTON aliases follow reassignment and disappear from former actions'
$themeHashes=@()
foreach($theme in @('text','icons','pink','mint','text:cyan','icons:crimson','text:indigo','icons:dark')){
    $themed=[GtaKeyboard.Keyboard]::Generate($defaults,$source,$theme)
    Check ($themed.pack.Length -gt 1000 -and [Text.Encoding]::ASCII.GetString($themed.pack,0,8) -eq 'GTAICN03') "Theme $theme failed to generate GTAICN03 pack."
    $themeHashes+=@($themed.sha256)
}
Check (@($themeHashes | Select-Object -Unique).Count -eq 8) 'Keyboard mode and color themes are not distinct.'
Write-Output 'PASS: Text/Icons modes and keyboard color themes produce distinct native packs'
@{passed=$true;checks=9;fixtureRoot=$root} | ConvertTo-Json | Set-Content (Join-Path $PSScriptRoot 'KEYBOARD-VALIDATION.json') -Encoding UTF8
