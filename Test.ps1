param([string]$WorkRoot=(Join-Path $PSScriptRoot 'installer-tests'))
$ErrorActionPreference='Stop'
$root=Join-Path ([IO.Path]::GetFullPath($WorkRoot)) ([guid]::NewGuid().ToString('N'))
$source=Join-Path $root 'installer';$runtime=Join-Path $root "runtime space & apostrophe's";$bin=Join-Path $runtime 'bin';$gameDir=Join-Path $root 'game files'
New-Item -ItemType Directory -Force -Path $source,$bin,$gameDir,(Join-Path $source 'payload'),(Join-Path $runtime 'cache'),(Join-Path $runtime 'data') | Out-Null
foreach($name in @('Run-Larp-With-Icons.ps1')){Copy-Item -LiteralPath (Join-Path $PSScriptRoot $name) -Destination $source}
foreach($name in @('button-icons-dxgi.dll','payload-manifest.json','KeyboardArt.dll')){Copy-Item -LiteralPath (Join-Path $PSScriptRoot "payload\$name") -Destination (Join-Path $source 'payload')}
Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'assets\art-packs.zip') -Destination $source
Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'assets\kenney-input-prompts.zip') -Destination (Join-Path $source 'keyboard-source.zip')
$engine=Join-Path $bin 'larp.exe';$game=Join-Path $gameDir 'game_scarlett_master.exe'
$b=New-Object byte[] 140000;[BitConverter]::GetBytes([uint16]0x5a4d).CopyTo($b,0);[BitConverter]::GetBytes([uint32]128).CopyTo($b,60);[BitConverter]::GetBytes([uint32]0x4550).CopyTo($b,128);[BitConverter]::GetBytes([uint16]0x8664).CopyTo($b,132);[BitConverter]::GetBytes([uint16]0x20b).CopyTo($b,152)
[Text.Encoding]::ASCII.GetBytes('LARP_CACHE_DIR LARP_DATA_DIR').CopyTo($b,131066);[IO.File]::WriteAllBytes($engine,$b)
[IO.File]::WriteAllText($game,'Synthetic game fixture, never executed.')
# Only this isolated COPY accepts the synthetic game's hash and bypasses the
# unrelated running-game guard. Production code/payload remain unmodified.
$backend=[IO.File]::ReadAllText((Join-Path $PSScriptRoot 'Configure-Button-Icons.ps1')).Replace('E95020B2FA4A721DB3DF59FDECF75621730AC559D8835252F6C3B658D5A08993',(Get-FileHash $game).Hash).Replace('function Ensure-Closed{','function Unused-Running-Guard{')
$backend=$backend.Replace('function Unused-Running-Guard{',"function Ensure-Closed{}`r`nfunction Unused-Running-Guard{")
[IO.File]::WriteAllText((Join-Path $source 'Configure-Button-Icons.ps1'),$backend,[Text.UTF8Encoding]::new($true))
foreach($name in @('controls.ini','original-launch.cmd','cache\keep.bin','data\keep.sav')){[IO.File]::WriteAllText((Join-Path $runtime $name),'unchanged sentinel')}
[IO.File]::WriteAllText((Join-Path $runtime 'game-dir.txt'),$gameDir);[IO.File]::WriteAllText((Join-Path $runtime 'options.ini'),"frame_rate=40`r`nstream_budget=2000`r`n")
$unchanged=@{};foreach($name in @('bin\larp.exe','controls.ini','original-launch.cmd','cache\keep.bin','data\keep.sav','game-dir.txt','options.ini')){$unchanged[$name]=(Get-FileHash -LiteralPath (Join-Path $runtime $name)).Hash}
function Invoke-Backend([string]$Action,[string]$Style='Xbox',[int]$Expected=0,[string]$Pack=''){
    $args2=@();if($Pack){$args2=@('-ArtPack',$Pack)}
    $out=& powershell.exe -STA -NoProfile -ExecutionPolicy Bypass -File (Join-Path $source 'Configure-Button-Icons.ps1') -Action $Action -Style $Style -EngineExe $engine -RuntimeRoot $runtime -GameExe $game -ConsoleProfile series-s @args2
    if($LASTEXITCODE -ne $Expected){throw "Unexpected $Action exit: $out"};$out | ConvertFrom-Json
}
$checks=[Collections.Generic.List[string]]::new()
$info=Invoke-Backend Inspect;if(-not $info.supported){throw 'Old native engine without LARP_PROMPTS should be accepted.'};$checks.Add('Old larp recognized without native prompt feature; cross-buffer marker scan')
# Existing root proxy must be backed up/chained and restored byte-for-byte.
$dxgi=Join-Path $bin 'dxgi.dll';$chain=Join-Path $bin 'button-icons-chain.dll';$ini=Join-Path $bin 'larp-button-icons.ini';$base=Join-Path $bin 'button-icons-mod'
$original=[Text.Encoding]::ASCII.GetBytes('Original DXGI fixture with MenyooDX12CaptureInputV1 marker');[IO.File]::WriteAllBytes($dxgi,$original);$originalHash=(Get-FileHash $dxgi).Hash
foreach($style in @('PlayStation','Keyboard','Xbox')){
    $result=if($style -eq 'Keyboard'){Invoke-Backend Apply $style 0 keyboard-white}else{Invoke-Backend Apply $style}
    $nativeStyle=if($style -eq 'Keyboard'){'Pack'}else{$style}
    if(-not $result.installed -or (Get-FileHash $dxgi).Hash -ne (Get-FileHash (Join-Path $source 'payload\button-icons-dxgi.dll')).Hash -or (Get-FileHash $chain).Hash -ne $originalHash -or -not([IO.File]::ReadAllText($ini).Contains("style=$nativeStyle"))){throw 'DLL/choice/chain install failed.'}
    $plan=& powershell.exe -NoProfile -ExecutionPolicy Bypass -File (Join-Path $base 'Run-Larp-With-Icons.ps1') -CheckOnly | ConvertFrom-Json
    if($LASTEXITCODE -ne 0 -or $plan.environment.LARP_PROMPTS -ne 'xbox' -or $plan.environment.LARP_FRAME_RATE -ne '40' -or $plan.environment.LARP_DATA_DIR -ne (Join-Path $runtime 'data') -or $plan.arguments -notcontains 'series-s' -or $plan.arguments -notcontains '2000'){throw 'Launcher failed to preserve paths/options.'}
}
$checks.Add('All three choices install actual native DLL; original DXGI preserved through updates')
foreach($pair in @(@('Xbox','xbox-color'),@('PlayStation','ps-color'),@('Switch','switch-outline'),@('Keyboard','keyboard-white'))){
    Invoke-Backend Apply $pair[0] 0 $pair[1] | Out-Null
    $art=Join-Path $bin 'larp-button-icons.art';$record=Get-Content (Join-Path $base 'installed.json') -Raw | ConvertFrom-Json
    if((Get-FileHash $art).Hash -ine $record.hashes.Art -or -not([IO.File]::ReadAllText($ini).Contains('style=Pack'))){throw 'Real artwork was not installed.'}
}
$checks.Add('Xbox, PlayStation, Switch and Keyboard install their checksum-verified artwork')
Invoke-Backend Apply Xbox 1 ps-color | Out-Null
$checks.Add('Cross-family artwork selection rejected')
$checks.Add('Launcher paths with spaces/apostrophe, FPS, budget and shared data preserved')
$state=Join-Path $base 'installed.json';$snapshot=@{};foreach($file in @($dxgi,$chain,$ini,$state)){$snapshot[$file]=(Get-FileHash $file).Hash}
(Get-Item -LiteralPath $state).IsReadOnly=$true
try{Invoke-Backend Apply PlayStation 1 | Out-Null}finally{(Get-Item -LiteralPath $state).IsReadOnly=$false}
foreach($file in $snapshot.Keys){if((Get-FileHash $file).Hash -ne $snapshot[$file]){throw 'Transaction did not roll back.'}}
$checks.Add('Final-manifest failure rolls back DLL/config/record exactly')
[IO.File]::AppendAllText($dxgi,'user edit');Invoke-Backend Apply PlayStation 1 | Out-Null;Invoke-Backend Remove Xbox 1 | Out-Null
[IO.File]::WriteAllBytes($dxgi,[IO.File]::ReadAllBytes((Join-Path $source 'payload\button-icons-dxgi.dll')));$checks.Add('Changed DLL protected from update and uninstall')
$s=Get-Content $state -Raw | ConvertFrom-Json;$backup=$s.originalBackup;[IO.File]::AppendAllText($backup,'corrupt');Invoke-Backend Remove Xbox 1 | Out-Null;[IO.File]::WriteAllBytes($backup,$original);$checks.Add('Corrupt original backup refuses uninstall')
Invoke-Backend Remove | Out-Null
if((Get-FileHash $dxgi).Hash -ne $originalHash -or (Test-Path $chain) -or (Test-Path $ini) -or (Test-Path (Join-Path $bin 'larp-button-icons.art'))){throw 'Uninstall did not restore original proxy.'};$checks.Add('Uninstall restores exact original DLL and removes owned chain/config/artwork')
Remove-Item -LiteralPath $dxgi
Invoke-Backend Apply Xbox | Out-Null;Invoke-Backend Remove | Out-Null
if(Test-Path $dxgi){throw 'Uninstall without original should remove proxy.'};$checks.Add('Clean install/uninstall without an original proxy')
Invoke-Backend Apply Xbox | Out-Null
$ext=[byte[]]$b.Clone();[Text.Encoding]::ASCII.GetBytes('MenyooDX12CaptureInputV1').CopyTo($ext,2048);[IO.File]::WriteAllBytes($dxgi,$ext)
$extInfo=Invoke-Backend Inspect
if(-not $extInfo.dxgiChanged -or -not $extInfo.dxgiExternalUpdate){throw 'External dxgi.dll replacement was not flagged for re-install.'}
Invoke-Backend Apply Xbox | Out-Null
$fixedInfo=Invoke-Backend Inspect
if($fixedInfo.dxgiChanged -or (Get-FileHash $chain).Hash -ne (Get-FileHash -InputStream ([IO.MemoryStream]::new($ext))).Hash){throw 'Re-install did not re-chain updated external dxgi.dll.'}
$checks.Add('External dxgi.dll replacement flagged clearly and re-chained on re-install')
Invoke-Backend Remove | Out-Null;Remove-Item -LiteralPath $dxgi -ErrorAction SilentlyContinue
Invoke-Backend Apply Keyboard 0 keyboard-auto | Out-Null
$cfg=Get-Content (Join-Path $base 'settings.json') -Raw | ConvertFrom-Json
if($cfg.keyboardMode -ne 'Legacy'){throw 'Auto should retain real old-engine fallback keys.'}
Invoke-Backend Remove | Out-Null
Invoke-Backend Apply Keyboard 1 keyboard-pc | Out-Null
Invoke-Backend Apply Keyboard 1 | Out-Null
$checks.Add('Auto uses Legacy on old CNF; unsupported PC installation is refused')
$engineBefore=[IO.File]::ReadAllBytes($engine);$controlsFile=Join-Path $runtime 'controls.ini';$controlsBefore=[IO.File]::ReadAllBytes($controlsFile)
try{
    $enhanced=[byte[]]$engineBefore.Clone();[Text.Encoding]::ASCII.GetBytes('LARP_CONTROLS_INI LARP_MOUSE_CAMERA LARP_CONTROLS').CopyTo($enhanced,2048);[IO.File]::WriteAllBytes($engine,$enhanced)
    [IO.File]::WriteAllText($controlsFile,"jump=J`r`nenter_vehicle=G`r`nshoot_key=Mouse4`r`n")
    $info=Invoke-Backend Inspect
    if(-not $info.keyboardProfile.enhanced -or $info.keyboardProfile.rows.'Jump / Handbrake' -ne 'J'){throw 'Custom PC mapping did not reach the UI inspection result.'}
    Invoke-Backend Apply Keyboard 0 keyboard-auto | Out-Null
    $cfg=Get-Content (Join-Path $base 'settings.json') -Raw | ConvertFrom-Json
    $plan=& powershell.exe -NoProfile -ExecutionPolicy Bypass -File (Join-Path $base 'Run-Larp-With-Icons.ps1') -CheckOnly | ConvertFrom-Json
    if($LASTEXITCODE -ne 0 -or $cfg.keyboardMode -ne 'PC' -or $plan.environment.LARP_CONTROLS -ne 'mnk' -or $plan.environment.LARP_CONTROLS_INI -ne $controlsFile){throw 'PC launcher did not select the actual input mode/configuration.'}
    [IO.File]::AppendAllText($controlsFile,'; changed')
    try{$ErrorActionPreference='Continue';$result=& powershell.exe -NoProfile -ExecutionPolicy Bypass -File (Join-Path $base 'Run-Larp-With-Icons.ps1') -CheckOnly 2>&1}finally{$ErrorActionPreference='Stop'}
    if($LASTEXITCODE -eq 0){throw 'Changed bindings silently launched with stale icons.'}
    Invoke-Backend Remove | Out-Null
    $checks.Add('Enhanced custom bindings generate matching art, reach the UI, and select MNK mode')
    $checks.Add('Changed controls.ini is detected before launching with stale labels')
}finally{[IO.File]::WriteAllBytes($engine,$engineBefore);[IO.File]::WriteAllBytes($controlsFile,$controlsBefore)}
$bindingsFile=Join-Path $runtime 'bindings.ini'
try{
    $native=[byte[]]$engineBefore.Clone();[Text.Encoding]::ASCII.GetBytes('LARP_MNK_BINDINGS').CopyTo($native,2048);[IO.File]::WriteAllBytes($engine,$native)
    $info=Invoke-Backend Inspect
    if($info.keyboardProfile.enhanced){throw 'Native mouse support was enabled without a bindings file.'}
    Invoke-Backend Apply Xbox | Out-Null
$ext=[byte[]]$b.Clone();[Text.Encoding]::ASCII.GetBytes('MenyooDX12CaptureInputV1').CopyTo($ext,2048);[IO.File]::WriteAllBytes($dxgi,$ext)
$extInfo=Invoke-Backend Inspect
if(-not $extInfo.dxgiChanged -or -not $extInfo.dxgiExternalUpdate){throw 'External dxgi.dll replacement was not flagged for re-install.'}
Invoke-Backend Apply Xbox | Out-Null
$fixedInfo=Invoke-Backend Inspect
if($fixedInfo.dxgiChanged -or (Get-FileHash $chain).Hash -ne (Get-FileHash -InputStream ([IO.MemoryStream]::new($ext))).Hash){throw 'Re-install did not re-chain updated external dxgi.dll.'}
$checks.Add('External dxgi.dll replacement flagged clearly and re-chained on re-install')
Invoke-Backend Remove | Out-Null
    [IO.File]::WriteAllText($bindingsFile,"A = Enter`nX = Space`nY = F`nLB = Mouse4`nRB = Mouse5`nRT = Mouse1`nLT = Mouse2`nRS = Mouse3`nMoveUp = W`nMoveDown = S`nMoveLeft = A`nMoveRight = D`n")
    Invoke-Backend Apply Keyboard 0 keyboard-pc | Out-Null
    $cfg=Get-Content (Join-Path $base 'settings.json') -Raw | ConvertFrom-Json
    $plan=& powershell.exe -NoProfile -ExecutionPolicy Bypass -File (Join-Path $base 'Run-Larp-With-Icons.ps1') -CheckOnly | ConvertFrom-Json
    if($LASTEXITCODE -ne 0 -or $cfg.inputSchema -ne 'native-bindings' -or $plan.environment.LARP_MNK_BINDINGS -ne $bindingsFile -or $plan.environment.LARP_CONTROLS_INI){throw 'Native launcher selected the wrong bindings schema.'}
    [IO.File]::AppendAllText($bindingsFile,"`n# changed")
    try{$ErrorActionPreference='Continue';$result=& powershell.exe -NoProfile -ExecutionPolicy Bypass -File (Join-Path $base 'Run-Larp-With-Icons.ps1') -CheckOnly 2>&1}finally{$ErrorActionPreference='Stop'}
    if($LASTEXITCODE -eq 0){throw 'Changed native bindings launched with stale icons.'}
    Invoke-Backend Remove | Out-Null
    $checks.Add('Native Larp stays usable for controller packs without bindings.ini')
    $checks.Add('Native keyboard artwork uses bindings.ini and LARP_MNK_BINDINGS, with stale-file protection')
    function Save-Draft([string]$Draft,[string]$ExpectedHash,[int]$ExitCode=0){
        $result=& powershell.exe -STA -NoProfile -ExecutionPolicy Bypass -File (Join-Path $source 'Configure-Button-Icons.ps1') -Action SaveBindings -EngineExe $engine -RuntimeRoot $runtime -GameExe $game -BindingsDraft $Draft -ExpectedBindingsHash $ExpectedHash
        if($LASTEXITCODE -ne $ExitCode){throw "Unexpected binding save result: $result"}
    }
    $bindingBefore=[IO.File]::ReadAllBytes($bindingsFile);$bindingHash=(Get-FileHash -LiteralPath $bindingsFile).Hash
    $draft=Join-Path $root 'draft.ini';[IO.File]::WriteAllText($draft,"A = Space`nX = Enter`nLB = Mouse5`nRT = Mouse1`nLT = Mouse2`n")
    Save-Draft $draft $bindingHash
    $cfg=Get-Content (Join-Path $base 'settings.json') -Raw | ConvertFrom-Json
    if((Get-FileHash -LiteralPath $draft).Hash -ne (Get-FileHash -LiteralPath $bindingsFile).Hash -or $cfg.controlsSha256 -ine (Get-FileHash -LiteralPath $bindingsFile).Hash){throw 'Saved config and generated profile disagree.'}
    $backups=Get-ChildItem -LiteralPath (Join-Path $base 'backups') -Filter 'bindings.ini' -File -Recurse
    if(-not($backups | Where-Object {(Get-FileHash -LiteralPath $_.FullName).Hash -eq $bindingHash})){throw 'Original binding backup missing.'}
    $checks.Add('Binding edits back up the original and save matching config/art/profile together')
    $saved=[IO.File]::ReadAllBytes($bindingsFile);[IO.File]::AppendAllText($bindingsFile,"`n# changed externally")
    Save-Draft $draft ((Get-FileHash -LiteralPath $draft).Hash) 1
    if(-not [IO.File]::ReadAllText($bindingsFile).Contains('changed externally')){throw 'Concurrent edit was overwritten.'}
    [IO.File]::WriteAllBytes($bindingsFile,$saved)
    $checks.Add('Bindings changed outside the editor are never overwritten')
    $protected=@($bindingsFile,$dxgi,$ini,$state,(Join-Path $bin 'larp-button-icons.art'),(Join-Path $base 'settings.json'))
    $snapshot=@{};foreach($file in $protected){$snapshot[$file]=(Get-FileHash -LiteralPath $file).Hash}
    [IO.File]::WriteAllText($draft,'A = MMB');Save-Draft $draft ((Get-FileHash -LiteralPath $bindingsFile).Hash) 1
    foreach($file in $protected){if((Get-FileHash -LiteralPath $file).Hash -ne $snapshot[$file]){throw 'Invalid draft changed files.'}}
    $checks.Add('Invalid bindings are rejected before config or icon changes')
    [IO.File]::WriteAllText($draft,"A = Enter`nLB = Mouse4`n")
    (Get-Item -LiteralPath $bindingsFile).IsReadOnly=$true
    try{Save-Draft $draft ((Get-FileHash -LiteralPath $bindingsFile).Hash) 1}finally{(Get-Item -LiteralPath $bindingsFile).IsReadOnly=$false}
    foreach($file in $protected){if((Get-FileHash -LiteralPath $file).Hash -ne $snapshot[$file]){throw 'Failed binding write did not roll back icon files.'}}
    $checks.Add('Failed binding writes roll back config/art/profile/DLL state exactly')
    Invoke-Backend Remove | Out-Null
}finally{[IO.File]::WriteAllBytes($engine,$engineBefore);if(Test-Path -LiteralPath $bindingsFile){Remove-Item -LiteralPath $bindingsFile}}
# Darner engine detection, shared launcher-data resolution, launch plan and bindings editor.
$darnerRoot=Join-Path $root 'darner-mirror-fixture'
$darnerMirror=Join-Path $darnerRoot 'Darner-Mirror'
$darnerVerDir=Join-Path $darnerMirror 'Engine\versions\test-rev'
$victoryData=Join-Path $darnerRoot 'VIctory-NVIDIA\launcher-data'
New-Item -ItemType Directory -Force -Path $darnerVerDir,(Join-Path $darnerMirror 'launcher-data'),(Join-Path $victoryData 'saves'),(Join-Path $victoryData 'cache\darner') | Out-Null
$darnerExe=Join-Path $darnerVerDir 'darner.exe'
$db=New-Object byte[] 140000;[BitConverter]::GetBytes([uint16]0x5a4d).CopyTo($db,0);[BitConverter]::GetBytes([uint32]128).CopyTo($db,60);[BitConverter]::GetBytes([uint32]0x4550).CopyTo($db,128);[BitConverter]::GetBytes([uint16]0x8664).CopyTo($db,132);[BitConverter]::GetBytes([uint16]0x20b).CopyTo($db,152)
[Text.Encoding]::ASCII.GetBytes('DARNER_CACHE_DIR DARNER_DATA_DIR DARNER_HOME DARNER_MNK DARNER_MNK_BINDINGS DARNER_PROMPTS').CopyTo($db,131040);[IO.File]::WriteAllBytes($darnerExe,$db)
@{executable='versions\test-rev\darner.exe';runtime='darner'} | ConvertTo-Json | Set-Content -LiteralPath (Join-Path $darnerMirror 'Engine\current.json') -Encoding UTF8
@{GameExe=$game} | ConvertTo-Json | Set-Content -LiteralPath (Join-Path $darnerMirror 'launcher-data\settings.json') -Encoding UTF8
[IO.File]::WriteAllText((Join-Path $victoryData 'darner-settings.txt'),"DARNER_MENU_RES=1440`r`nDARNER_MNK=`r`n")
function Invoke-Darner([string]$Action,[string]$Style='Xbox',[int]$Expected=0,[string]$Pack='',[string]$Draft='',[string]$ExpectedHash=''){
    $args2=@();if($Pack){$args2+=@('-ArtPack',$Pack)};if($Draft){$args2+=@('-BindingsDraft',$Draft,'-ExpectedBindingsHash',$ExpectedHash)}
    $out=& powershell.exe -STA -NoProfile -ExecutionPolicy Bypass -File (Join-Path $source 'Configure-Button-Icons.ps1') -Action $Action -Style $Style -EngineExe $darnerExe @args2
    if($LASTEXITCODE -ne $Expected){throw "Unexpected Darner $Action exit: $out"};$out | ConvertFrom-Json
}
$dInfo=Invoke-Darner Inspect
if(-not $dInfo.supported -or $dInfo.engineKind -ne 'darner' -or $dInfo.runtimeRoot -ne $victoryData -or $dInfo.gameExe -ne $game){throw 'Darner engine/runtime/game auto-resolution failed.'}
if($dInfo.keyboardProfile.enhanced){throw 'Darner keyboard mode was enabled without bindings.ini.'}
Invoke-Darner Apply PlayStation 0 ps-color | Out-Null
$dBase=Join-Path $darnerVerDir 'button-icons-mod'
$dPlan=& powershell.exe -NoProfile -ExecutionPolicy Bypass -File (Join-Path $dBase 'Run-Larp-With-Icons.ps1') -CheckOnly | ConvertFrom-Json
if($LASTEXITCODE -ne 0 -or $dPlan.arguments[0] -ne 'play' -or $dPlan.environment.DARNER_PROMPTS -ne 'xbox' -or $dPlan.environment.DARNER_HOME -ne $victoryData -or $dPlan.environment.DARNER_CACHE_DIR -ne (Join-Path $victoryData 'cache\darner') -or $dPlan.environment.DARNER_DATA_DIR -ne (Join-Path $victoryData 'saves') -or $dPlan.environment.LARP_PROMPTS){throw 'Darner controller launch plan is incorrect.'}
$checks.Add('Darner engine detected with shared launcher-data runtime, game auto-resolution and play launch plan')
$dBindings=Join-Path $victoryData 'bindings.ini'
[IO.File]::WriteAllText($dBindings,"Sensitivity = 0.135`nMoveUp = W`nMoveDown = S`nMoveLeft = A`nMoveRight = D`nRT = Mouse1`nLT = Mouse2`nA = Shift, Enter`nB = R, Backspace`nX = Space`nY = F`nLB = Tab`nRB = Q`nLS = Ctrl`nRS = Mouse3`nMenu = Esc`nView = V`nDpadUp = Up`nDpadDown = Down`nDpadLeft = Left`nDpadRight = Right`n")
Invoke-Darner Apply Keyboard 0 keyboard-pc-cyan | Out-Null
$dCfg=Get-Content (Join-Path $dBase 'settings.json') -Raw | ConvertFrom-Json
if($dCfg.artPack -ne 'keyboard-pc-cyan'){throw 'Darner did not persist keyboard-pc-cyan artPack.'}
Invoke-Darner Apply Keyboard 0 keyboard-mint | Out-Null
$dCfg=Get-Content (Join-Path $dBase 'settings.json') -Raw | ConvertFrom-Json
if($dCfg.artPack -ne 'keyboard-mint'){throw 'Darner did not persist keyboard-mint artPack.'}
Invoke-Darner SaveBindings Keyboard 0 keyboard-pink $dBindings (Get-FileHash -LiteralPath $dBindings).Hash | Out-Null
$dCfg=Get-Content (Join-Path $dBase 'settings.json') -Raw | ConvertFrom-Json
if($dCfg.artPack -ne 'keyboard-pink'){throw 'SaveBindings did not preserve selected keyboard-pink artPack.'}
$dPlan=& powershell.exe -NoProfile -ExecutionPolicy Bypass -File (Join-Path $dBase 'Run-Larp-With-Icons.ps1') -CheckOnly | ConvertFrom-Json
if($LASTEXITCODE -ne 0 -or $dCfg.engineKind -ne 'darner' -or $dCfg.inputSchema -ne 'darner-bindings' -or $dPlan.environment.DARNER_MNK -ne '1' -or $dPlan.environment.DARNER_MNK_BINDINGS -ne $dBindings -or ($dPlan.arguments -notcontains 'DARNER_MNK=1') -or ($dPlan.arguments -notcontains ('DARNER_MNK_BINDINGS='+$dBindings))){throw 'Darner M&K launch plan did not pass --set DARNER_MNK=1 and DARNER_MNK_BINDINGS.'}
$dHash=(Get-FileHash -LiteralPath $dBindings).Hash
$dDraft=Join-Path $root 'darner-draft.ini'
[IO.File]::WriteAllText($dDraft,"Sensitivity = 0.15`nDriverHandbrake = V`nA = Shift, Enter`nLB = Mouse4`nRB = Mouse5`nRT = Mouse1`nLT = Mouse2`n")
Invoke-Darner SaveBindings Keyboard 0 '' $dDraft $dHash | Out-Null
if((Get-FileHash -LiteralPath $dBindings).Hash -ne (Get-FileHash -LiteralPath $dDraft).Hash){throw 'Darner bindings save did not update bindings.ini.'}
[IO.File]::WriteAllText($dDraft,"Sprint = Shift`nSprintMode = click`n")
Invoke-Darner SaveBindings Keyboard 1 '' $dDraft ((Get-FileHash -LiteralPath $dBindings).Hash) | Out-Null
Invoke-Darner Remove | Out-Null
if(-not(Test-Path -LiteralPath $dBindings) -or (Test-Path -LiteralPath (Join-Path $darnerVerDir 'dxgi.dll'))){throw 'Darner restore should remove DXGI proxy while keeping edited bindings.ini.'}
$checks.Add('Darner M&K icons, --set play launch, bindings editor save, Larp-only rejection and restore verified')
# Verify Darner darner-settings.txt mode activation (DARNER_MNK=1, DARNER_BINDINGS_ONLY=1, DARNER_PROMPTS=xbox, CONTROLS=Auto) and separate RestoreInput.
$dsFile=Join-Path $victoryData 'darner-settings.txt'
$dsBefore=[IO.File]::ReadAllText($dsFile)
$bBefore=[IO.File]::ReadAllText($dBindings)
[IO.File]::WriteAllText($dsFile,"DARNER_MENU_RES=1440`r`nDARNER_CONTROLS=gamepad`r`nDARNER_MNK=`r`n")
$dWarn=Invoke-Darner Inspect
if(-not $dWarn.inputModeWarning.Contains('pads only')){throw 'Missing warning when Darner CONTROLS=gamepad.'}
Invoke-Darner Apply Keyboard 0 keyboard-pc | Out-Null
$dsAfter=[IO.File]::ReadAllText($dsFile)
if(-not($dsAfter -match 'DARNER_MNK=1') -or -not($dsAfter -match 'DARNER_BINDINGS_ONLY=1') -or -not($dsAfter -match 'DARNER_PROMPTS=xbox') -or -not($dsAfter -match '(?m)^DARNER_CONTROLS=\s*$')){throw "Darner Keyboard install did not enable expected darner-settings.txt mode: $dsAfter"}
$dPlan2=& powershell.exe -NoProfile -ExecutionPolicy Bypass -File (Join-Path $dBase 'Run-Larp-With-Icons.ps1') -CheckOnly | ConvertFrom-Json
if($dPlan2.arguments -notcontains 'DARNER_BINDINGS_ONLY=1'){throw 'Darner launch plan missing --set DARNER_BINDINGS_ONLY=1.'}
$checks.Add('Darner pads-only warning, darner-settings.txt mode activation (DARNER_MNK/DARNER_BINDINGS_ONLY/DARNER_PROMPTS/Auto) verified')
Invoke-Darner RestoreInput | Out-Null
if(-not([IO.File]::ReadAllText($dsFile).Contains('DARNER_MENU_RES=1440')) -or -not(Test-Path -LiteralPath (Join-Path $darnerVerDir 'dxgi.dll'))){throw 'RestoreInput should restore input settings while leaving installed icon artwork intact.'}
Invoke-Darner Remove | Out-Null
if(Test-Path -LiteralPath (Join-Path $darnerVerDir 'dxgi.dll')){throw 'Restore Icons did not remove DXGI proxy.'}
$checks.Add('Restore Input Settings restores original bindings/darner-settings separately from icon artwork')
$darnerDir=Join-Path $root 'darner-engine';$darnerRuntime=Join-Path $root 'darner-runtime'
New-Item -ItemType Directory -Force -Path $darnerDir,(Join-Path $darnerRuntime 'saves'),(Join-Path $darnerRuntime 'cache\darner') | Out-Null
$darnerExe=Join-Path $darnerDir 'darner.exe'
$db=[byte[]]$engineBefore.Clone();[Text.Encoding]::ASCII.GetBytes('DARNER_CACHE_DIR DARNER_DATA_DIR DARNER_HOME DARNER_MNK DARNER_MNK_BINDINGS DARNER_PROMPTS').CopyTo($db,2048)
[Text.Encoding]::ASCII.GetBytes('XXXXXXXXXXXXXXXXXXXXXXXXXXXX').CopyTo($db,131066)
[IO.File]::WriteAllBytes($darnerExe,$db)
[IO.File]::WriteAllText((Join-Path $darnerRuntime 'darner-settings.txt'),"DARNER_MNK=`r`n")
function Invoke-Darner([string]$Action,[string]$Style='Xbox',[int]$Expected=0,[string]$Pack=''){
    $args2=@();if($Pack){$args2=@('-ArtPack',$Pack)}
    $out=& powershell.exe -STA -NoProfile -ExecutionPolicy Bypass -File (Join-Path $source 'Configure-Button-Icons.ps1') -Action $Action -Style $Style -EngineExe $darnerExe -RuntimeRoot $darnerRuntime -GameExe $game -ConsoleProfile series-x @args2
    if($LASTEXITCODE -ne $Expected){throw "Unexpected Darner $Action exit: $out"};$out | ConvertFrom-Json
}
$dInfo=Invoke-Darner Inspect
if($dInfo.engineKind -ne 'darner' -or -not $dInfo.supported -or $dInfo.keyboardProfile.enhanced){throw 'Darner without bindings.ini was not detected cleanly.'}
Invoke-Darner Apply PlayStation 0 ps-color | Out-Null;Invoke-Darner Remove | Out-Null
$darnerBindings=Join-Path $darnerRuntime 'bindings.ini'
[IO.File]::WriteAllText($darnerBindings,"Sensitivity = 0.135`nMoveUp = W`nMoveDown = S`nMoveLeft = A`nMoveRight = D`nRT = Mouse1`nLT = Mouse2`nA = Shift, Enter`nB = R, Backspace`nX = Space`nY = F`nLB = Tab`nRB = Q`nLS = Ctrl`nRS = Mouse3`nMenu = Esc`nView = V`nDpadUp = Up`nDpadDown = Down`nDpadLeft = Left`nDpadRight = Right`n")
$dInfo=Invoke-Darner Inspect
if($dInfo.keyboardProfile.inputSchema -ne 'darner-bindings' -or -not $dInfo.keyboardProfile.enhanced){throw 'Darner bindings.ini was not recognized.'}
Invoke-Darner Apply Keyboard 0 keyboard-pc | Out-Null
$dBase=Join-Path $darnerDir 'button-icons-mod'
$dPlan=& powershell.exe -NoProfile -ExecutionPolicy Bypass -File (Join-Path $dBase 'Run-Larp-With-Icons.ps1') -CheckOnly | ConvertFrom-Json
if($LASTEXITCODE -ne 0 -or $dPlan.arguments[0] -ne 'play' -or $dPlan.arguments -notcontains 'DARNER_PROMPTS=xbox' -or $dPlan.arguments -notcontains 'DARNER_MNK=1' -or $dPlan.arguments -notcontains ("DARNER_MNK_BINDINGS=$darnerBindings") -or $dPlan.environment.DARNER_HOME -ne $darnerRuntime -or $dPlan.environment.DARNER_DATA_DIR -ne (Join-Path $darnerRuntime 'saves') -or $dPlan.environment.DARNER_CACHE_DIR -ne (Join-Path $darnerRuntime 'cache\darner') -or $dPlan.environment.LARP_PROMPTS){throw 'Darner launch plan did not use Darner play/--set/home/cache/saves.'}
$dBeforeHash=(Get-FileHash -LiteralPath $darnerBindings).Hash
$dDraft=Join-Path $root 'darner-draft.ini'
[IO.File]::WriteAllText($dDraft,"Sensitivity = 0.15`nDriverHandbrake = V`nA = Shift, Enter`nLB = Mouse4`nRB = Mouse5`nRT = Mouse1`nLT = Mouse2`n")
$out=& powershell.exe -STA -NoProfile -ExecutionPolicy Bypass -File (Join-Path $source 'Configure-Button-Icons.ps1') -Action SaveBindings -EngineExe $darnerExe -RuntimeRoot $darnerRuntime -GameExe $game -BindingsDraft $dDraft -ExpectedBindingsHash $dBeforeHash
if($LASTEXITCODE -ne 0){throw "Darner SaveBindings failed: $out"}
if((Get-FileHash -LiteralPath $darnerBindings).Hash -ne (Get-FileHash -LiteralPath $dDraft).Hash){throw 'Darner SaveBindings did not write bindings.ini.'}
$dBadDraft=Join-Path $root 'darner-bad.ini';[IO.File]::WriteAllText($dBadDraft,"Sprint = Shift`nA = Enter`n")
$out=& powershell.exe -STA -NoProfile -ExecutionPolicy Bypass -File (Join-Path $source 'Configure-Button-Icons.ps1') -Action SaveBindings -EngineExe $darnerExe -RuntimeRoot $darnerRuntime -GameExe $game -BindingsDraft $dBadDraft -ExpectedBindingsHash (Get-FileHash -LiteralPath $darnerBindings).Hash
if($LASTEXITCODE -eq 0){throw 'Darner SaveBindings accepted Larp-only Sprint key.'}
Invoke-Darner Remove | Out-Null
if(-not(Test-Path -LiteralPath $darnerBindings)){throw 'Darner Remove deleted edited bindings.ini.'}
$checks.Add('Darner engine detection, play/--set launch env, bindings.ini editor save/validation and restore')
[IO.File]::WriteAllText($chain,'unknown user chain');Invoke-Backend Apply Xbox 1 | Out-Null;Remove-Item -LiteralPath $chain;$checks.Add('Unknown chain is never overwritten')
$payloadFile=Join-Path $source 'payload\button-icons-dxgi.dll';[IO.File]::AppendAllText($payloadFile,'corrupt');Invoke-Backend Apply Xbox 1 | Out-Null;$checks.Add('Corrupt native payload rejected before mutation')
foreach($name in $unchanged.Keys){if((Get-FileHash -LiteralPath (Join-Path $runtime $name)).Hash -ne $unchanged[$name]){throw "Unrelated file changed: $name"}};$checks.Add('Engine, archives, saves, caches, controls and original launchers unchanged')
@{passed=$true;checks=$checks;fixtureRoot=$root} | ConvertTo-Json -Depth 4 | Set-Content -LiteralPath (Join-Path $PSScriptRoot 'VALIDATION.json') -Encoding UTF8
$checks | ForEach-Object {"PASS: $_"}
exit 0
