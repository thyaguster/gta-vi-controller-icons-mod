param(
    [ValidateSet('Inspect','Apply','Remove','ForceRemove','SaveBindings','RestoreInput')][string]$Action='Inspect',
    [string]$EngineExe='',[string]$RuntimeRoot='',[string]$GameExe='',
    [ValidateSet('Xbox','PlayStation','Switch','Keyboard')][string]$Style='Xbox',
    [ValidatePattern('^([a-z]+-[a-z]+(-[a-z]+)?)?$')][string]$ArtPack='',
    [ValidateSet('series-x','series-s')][string]$ConsoleProfile='series-x',
    [switch]$Interactive,
    [string]$BindingsDraft='',[string]$ExpectedBindingsHash=''
)
$ErrorActionPreference='Stop'
[Console]::OutputEncoding=[Text.UTF8Encoding]::new($false)
$AppId='larp-button-icons-mod-v2'
$KnownGameHash='E95020B2FA4A721DB3DF59FDECF75621730AC559D8835252F6C3B658D5A08993'
function Hash([string]$Path){(Get-FileHash -LiteralPath $Path -Algorithm SHA256).Hash}
function Bytes([string]$Text){,[Text.UTF8Encoding]::new($false).GetBytes($Text)}
function Resolve-RealDirectory([string]$Dir){
    $current=[IO.Path]::GetFullPath($Dir)
    for($hop=0;$hop -lt 10;$hop++){
        $changed=$false
        $parts=$current.Split('\')
        $prefix=$parts[0]+'\'
        for($i=1;$i -lt $parts.Length;$i++){
            if(-not $parts[$i]){continue}
            $prefix=Join-Path $prefix $parts[$i]
            $item=Get-Item -LiteralPath $prefix -Force -ErrorAction SilentlyContinue
            if($item -and ($item.Attributes -band [IO.FileAttributes]::ReparsePoint) -and $item.Target){
                $target=if($item.Target -is [Array]){$item.Target[0]}else{[string]$item.Target}
                if($target.StartsWith('\??\')){$target=$target.Substring(4)}
                if(-not [IO.Path]::IsPathRooted($target)){$target=[IO.Path]::GetFullPath((Join-Path (Split-Path -Parent $prefix) $target))}
                $rest=if($i+1 -lt $parts.Length){($parts[($i+1)..($parts.Length-1)] -join '\')}else{''}
                $current=if($rest){[IO.Path]::GetFullPath((Join-Path $target $rest))}else{[IO.Path]::GetFullPath($target)}
                $changed=$true;break
            }
        }
        if(-not $changed){break}
    }
    return $current
}
function Native-Engine([string]$Path){
    if(-not(Test-Path -LiteralPath $Path -PathType Leaf)){throw 'Choose the Larp or Darner engine executable, not its launcher.'}
    $s=[IO.File]::OpenRead($Path)
    try{
        $b=[IO.BinaryReader]::new($s)
        if($s.Length -lt 256 -or $b.ReadUInt16() -ne 0x5a4d){throw 'Not a Windows executable.'}
        $s.Position=60;$pe=$b.ReadUInt32()
        if($pe -lt 64 -or $pe+256 -gt $s.Length){throw 'Invalid executable header.'}
        $s.Position=$pe
        if($b.ReadUInt32() -ne 0x4550 -or $b.ReadUInt16() -ne 0x8664){throw 'A Windows x64 Larp or Darner engine is required.'}
        $s.Position=$pe+24
        if($b.ReadUInt16() -ne 0x20b){throw 'A native x64 engine is required.'}
        $s.Position=$pe+24+112+14*8
        if($b.ReadUInt32() -ne 0){throw 'Choose larp.exe, larp-menyoo.exe or darner.exe, not a .NET launcher.'}
        $s.Position=0;$buffer=New-Object byte[] 131072;$tail='';$found=@{}
        while(($n=$s.Read($buffer,0,$buffer.Length)) -gt 0){
            $text=$tail+[Text.Encoding]::ASCII.GetString($buffer,0,$n)
            foreach($key in @('LARP_CACHE_DIR','LARP_DATA_DIR','LARP_CONTROLS','LARP_CONTROLS_INI','LARP_MOUSE_CAMERA','LARP_MNK_BINDINGS','DARNER_CACHE_DIR','DARNER_DATA_DIR','DARNER_HOME','DARNER_MNK','DARNER_MNK_BINDINGS','DARNER_BINDINGS_ONLY')){if($text.Contains($key)){$found[$key]=$true}}
            $tail=$text.Substring([Math]::Max(0,$text.Length-64))
        }
        $isLarp=[bool]($found.LARP_CACHE_DIR -and $found.LARP_DATA_DIR)
        $isDarner=[bool]($found.DARNER_CACHE_DIR -and $found.DARNER_DATA_DIR)
        if(-not($isLarp -or $isDarner)){throw 'This executable is not a recognized Larp or Darner engine.'}
        return @{
            engineKind=if($isDarner){'darner'}else{'larp'}
            darnerBindings=[bool]($isDarner -and $found.DARNER_MNK_BINDINGS)
            darnerBindingsOnly=[bool]($isDarner -and $found.DARNER_BINDINGS_ONLY)
            nativeBindings=[bool]((-not $isDarner) -and $found.LARP_MNK_BINDINGS)
            enhanced=[bool](($isDarner -and $found.DARNER_MNK_BINDINGS) -or ((-not $isDarner) -and ($found.LARP_MNK_BINDINGS -or ($found.LARP_CONTROLS -and $found.LARP_CONTROLS_INI -and $found.LARP_MOUSE_CAMERA))))
        }
    }finally{$s.Dispose()}
}
function Resolve-Selection{
    $fullEngine=[IO.Path]::GetFullPath($EngineExe)
    if(-not(Test-Path -LiteralPath $fullEngine -PathType Leaf)){throw 'Choose the Larp or Darner engine executable, not its launcher.'}
    $leafItem=Get-Item -LiteralPath $fullEngine -Force
    if($leafItem.Attributes -band [IO.FileAttributes]::ReparsePoint){throw 'Linked engine executable is not supported; select the actual executable.'}
    $realDir=Resolve-RealDirectory (Split-Path -Parent $fullEngine)
    $script:EngineExe=Join-Path $realDir (Split-Path -Leaf $fullEngine)
    $script:EngineFeatures=Native-Engine $script:EngineExe
    $darnerInstallRoot=''
    if($EngineFeatures.engineKind -eq 'darner'){
        $dir=Split-Path -Parent $EngineExe
        for($n=0;$n -lt 6 -and $dir;$n++){
            if(Test-Path -LiteralPath (Join-Path $dir 'Engine\current.json') -PathType Leaf){$darnerInstallRoot=$dir;break}
            $dir=Split-Path -Parent $dir
        }
    }
    if(-not $RuntimeRoot){
        if($EngineFeatures.engineKind -eq 'darner'){
            if($darnerInstallRoot){
                if((Split-Path -Leaf $darnerInstallRoot) -ieq 'Darner-Mirror'){
                    $shared=Join-Path (Split-Path -Parent $darnerInstallRoot) 'VIctory-NVIDIA\launcher-data'
                    if(Test-Path -LiteralPath $shared -PathType Container){$script:RuntimeRoot=$shared}
                }
                if(-not $RuntimeRoot){
                    $localData=Join-Path $darnerInstallRoot 'launcher-data'
                    if(Test-Path -LiteralPath $localData -PathType Container){$script:RuntimeRoot=$localData}
                }
            }
            if(-not $RuntimeRoot){
                $dir=Split-Path -Parent $EngineExe
                for($n=0;$n -lt 7 -and $dir;$n++){
                    if((Test-Path -LiteralPath (Join-Path $dir 'darner-settings.txt') -PathType Leaf) -or (Test-Path -LiteralPath (Join-Path $dir 'bindings.ini') -PathType Leaf) -or (Test-Path -LiteralPath (Join-Path $dir 'game-dir.txt') -PathType Leaf)){$script:RuntimeRoot=$dir;break}
                    $dir=Split-Path -Parent $dir
                }
            }
            if(-not $RuntimeRoot -and $env:DARNER_HOME -and (Test-Path -LiteralPath $env:DARNER_HOME -PathType Container)){$script:RuntimeRoot=$env:DARNER_HOME}
            if(-not $RuntimeRoot){$script:RuntimeRoot=Split-Path -Parent $EngineExe;if((Split-Path -Leaf $RuntimeRoot) -ieq 'bin'){$script:RuntimeRoot=Split-Path -Parent $RuntimeRoot}}
        }else{
            $dir=Split-Path -Parent $EngineExe
            for($n=0;$n -lt 7 -and $dir;$n++){
                if(Test-Path -LiteralPath (Join-Path $dir 'game-dir.txt')){$script:RuntimeRoot=$dir;break}
                $dir=Split-Path -Parent $dir
            }
            if(-not $RuntimeRoot){$script:RuntimeRoot=Split-Path -Parent $EngineExe;if((Split-Path -Leaf $RuntimeRoot) -ieq 'bin'){$script:RuntimeRoot=Split-Path -Parent $RuntimeRoot}}
        }
    }
    $script:RuntimeRoot=Resolve-RealDirectory $RuntimeRoot
    if(-not(Test-Path -LiteralPath $RuntimeRoot -PathType Container)){throw 'Runtime folder does not exist.'}
    if(-not $GameExe -and $EngineFeatures.engineKind -eq 'darner'){
        $settingsCandidates=@((Join-Path $RuntimeRoot 'settings.json'))
        if($darnerInstallRoot){$settingsCandidates+=(Join-Path $darnerInstallRoot 'launcher-data\settings.json')}
        foreach($settingsFile in $settingsCandidates){
            if(Test-Path -LiteralPath $settingsFile -PathType Leaf){
                try{
                    $parsed=Get-Content -LiteralPath $settingsFile -Raw | ConvertFrom-Json
                    if($parsed.GameExe -and (Test-Path -LiteralPath $parsed.GameExe -PathType Leaf)){$script:GameExe=[string]$parsed.GameExe;break}
                }catch{}
            }
        }
        if(-not $GameExe -and $env:DARNER_GAME_DIR){
            $cand=Join-Path $env:DARNER_GAME_DIR 'game_scarlett_master.exe'
            if(Test-Path -LiteralPath $cand -PathType Leaf){$script:GameExe=$cand}
        }
        if(-not $GameExe){
            $dir=if($darnerInstallRoot){Split-Path -Parent $darnerInstallRoot}else{Split-Path -Parent $RuntimeRoot}
            for($n=0;$n -lt 4 -and $dir;$n++){
                $cand=Join-Path $dir 'game_scarlett_master.exe'
                if(Test-Path -LiteralPath $cand -PathType Leaf){$script:GameExe=$cand;break}
                $dir=Split-Path -Parent $dir
            }
        }
    }
    if(-not $GameExe -and (Test-Path -LiteralPath (Join-Path $RuntimeRoot 'game-dir.txt'))){
        $script:GameExe=Join-Path ((Get-Content -LiteralPath (Join-Path $RuntimeRoot 'game-dir.txt') -TotalCount 1).Trim().Trim('"')) 'game_scarlett_master.exe'
    }
    if(-not $GameExe){
        $dir=$RuntimeRoot
        for($n=0;$n -lt 4 -and $dir;$n++){
            $cand=Join-Path $dir 'game_scarlett_master.exe'
            if(Test-Path -LiteralPath $cand -PathType Leaf){$script:GameExe=$cand;break}
            $dir=Split-Path -Parent $dir
        }
    }
    if($GameExe){$script:GameExe=[IO.Path]::GetFullPath($GameExe)}
}
function Paths{
    $engine=Split-Path -Parent $EngineExe;$base=Join-Path $engine 'button-icons-mod'
    @{Base=$base;Backups=(Join-Path $base 'backups');InputBackups=(Join-Path $base 'backups\original-input');InputManifest=(Join-Path $base 'backups\original-input\manifest.json');State=(Join-Path $base 'installed.json');Profile=(Join-Path $base 'settings.json');Runner=(Join-Path $base 'Run-Larp-With-Icons.ps1');Launcher=(Join-Path $engine 'Launch-Larp-Button-Icons.cmd');Dxgi=(Join-Path $engine 'dxgi.dll');Chain=(Join-Path $engine 'button-icons-chain.dll');Config=(Join-Path $engine 'larp-button-icons.ini');Art=(Join-Path $engine 'larp-button-icons.art')}
}
function Read-DarnerSettings([string]$Runtime){
    $file=Join-Path $Runtime 'darner-settings.txt'
    $map=@{}
    $exists=Test-Path -LiteralPath $file -PathType Leaf
    if($exists){
        foreach($line in Get-Content -LiteralPath $file){
            if($line -match '^\s*(DARNER_[A-Z0-9_]+)\s*=(.*)$'){$map[$Matches[1]]=$Matches[2].Trim()}
        }
    }
    $controls=if($map.ContainsKey('DARNER_CONTROLS') -and $map['DARNER_CONTROLS']){$map['DARNER_CONTROLS'].ToLowerInvariant()}else{'auto'}
    $mnk=$map.ContainsKey('DARNER_MNK') -and $map['DARNER_MNK'] -eq '1'
    $bindingsOnly=$map.ContainsKey('DARNER_BINDINGS_ONLY') -and $map['DARNER_BINDINGS_ONLY'] -eq '1'
    $nativeMouse=-not($map.ContainsKey('DARNER_NATIVE_MOUSE') -and $map['DARNER_NATIVE_MOUSE'] -eq '0')
    $prompts=if($map.ContainsKey('DARNER_PROMPTS')){$map['DARNER_PROMPTS']}else{''}
    $warning=''
    $summary=''
    if($controls -in @('gamepad','dualsense')){
        $warning="Darner CONTROLS is set to '$controls' (pads only — keyboard/mouse is ignored). Installing Keyboard + Mouse switches CONTROLS to Auto with DARNER_MNK=1 and DARNER_BINDINGS_ONLY=1 (keeping controller coexistence)."
        $summary="Pads only (CONTROLS=$controls)"
    }elseif(-not $mnk){
        $warning='Darner Mouse & Keyboard (DARNER_MNK) is currently OFF in darner-settings.txt. Installing Keyboard + Mouse enables DARNER_MNK=1 and DARNER_BINDINGS_ONLY=1 (keeping controller support via Auto).'
        $summary='Mouse & Keyboard OFF in darner-settings.txt'
    }elseif($nativeMouse -and -not $bindingsOnly){
        $warning='Darner native mouse is active without DARNER_BINDINGS_ONLY=1: custom buttons work, but triggers & movement still use Darner built-in keys. Installing or saving Keyboard + Mouse enables DARNER_BINDINGS_ONLY=1 so every custom binding in bindings.ini is honored.'
        $summary='Native mouse active (built-in axes; DARNER_BINDINGS_ONLY not set)'
    }else{
        $summary='Mouse & Keyboard active (DARNER_MNK=1, DARNER_BINDINGS_ONLY=1, CONTROLS=Auto — KB+M and controller coexist)'
    }
    return @{path=$file;exists=$exists;controls=$controls;mnk=$mnk;bindingsOnly=$bindingsOnly;nativeMouse=$nativeMouse;prompts=$prompts;summary=$summary;warning=$warning}
}
function Update-DarnerSettingsText([string]$Existing,[hashtable]$Updates){
    $lines=New-Object System.Collections.Generic.List[string]
    if($Existing){
        foreach($l in ($Existing.Replace("`r`n","`n").TrimEnd("`n").Split("`n"))){$lines.Add($l)}
    }else{
        $lines.Add('# Saved by the F1 menu; applied over the play settings at every start (an empty value: unset).')
    }
    $seen=@{}
    for($i=0;$i -lt $lines.Count;$i++){
        if($lines[$i] -match '^\s*(DARNER_[A-Z0-9_]+)\s*='){
            $k=$Matches[1]
            if($Updates.ContainsKey($k)){
                $lines[$i]="$k=$($Updates[$k])"
                $seen[$k]=$true
            }
        }
    }
    foreach($k in $Updates.Keys){
        if(-not $seen.ContainsKey($k)){$lines.Add("$k=$($Updates[$k])")}
    }
    return ($lines -join "`r`n")+"`r`n"
}
function Ensure-InputBackup($p,[string]$Kind,[string]$SourcePath){
    $manifest=@{appId=$AppId;files=@{}}
    if(Test-Path -LiteralPath $p.InputManifest -PathType Leaf){
        $existing=Get-Content -LiteralPath $p.InputManifest -Raw | ConvertFrom-Json
        foreach($prop in $existing.files.PSObject.Properties){$manifest.files[$prop.Name]=@{target=$prop.Value.target;backup=$prop.Value.backup;sha256=$prop.Value.sha256;existed=[bool]$prop.Value.existed}}
    }
    if($manifest.files.ContainsKey($Kind)){return}
    New-Item -ItemType Directory -Force -Path $p.InputBackups | Out-Null
    $leaf=if($Kind -eq 'darnerSettings'){'darner-settings.txt'}else{'bindings.ini'}
    $backupFile=Join-Path $p.InputBackups $leaf
    if(Test-Path -LiteralPath $SourcePath -PathType Leaf){
        $raw=[IO.File]::ReadAllBytes($SourcePath)
        [IO.File]::WriteAllBytes($backupFile,$raw)
        $manifest.files[$Kind]=@{target=[IO.Path]::GetFullPath($SourcePath);backup=$backupFile;sha256=(Hash $backupFile);existed=$true}
    }else{
        $manifest.files[$Kind]=@{target=[IO.Path]::GetFullPath($SourcePath);backup='';sha256='';existed=$false}
    }
    [IO.File]::WriteAllBytes($p.InputManifest,(Bytes ($manifest | ConvertTo-Json -Depth 6)))
}
function Read-State($p){
    if(Test-Path -LiteralPath $p.State){
        $state=Get-Content -LiteralPath $p.State -Raw | ConvertFrom-Json
        if($state.appId -ne $AppId){throw 'Unrecognized icon-mod installation record; no files were changed.'}
        return $state
    }
    return $null
}
function Keyboard-Profile {
    if($script:BindingEdit){return $script:BindingEdit.Profile}
    if(-not('GtaKeyboard.Keyboard' -as [type])){
        $library=Join-Path $PSScriptRoot 'KeyboardArt.dll'
        if(-not(Test-Path -LiteralPath $library)){$library=Join-Path $PSScriptRoot 'payload\KeyboardArt.dll'}
        [Reflection.Assembly]::Load([IO.File]::ReadAllBytes($library)) | Out-Null
    }
    if($EngineFeatures.darnerBindings){return [GtaKeyboard.Keyboard]::ReadDarner($EngineExe,$RuntimeRoot,[string]$env:DARNER_MNK_BINDINGS)}
    if($EngineFeatures.nativeBindings){return [GtaKeyboard.Keyboard]::ReadNative($EngineExe,$RuntimeRoot,[string]$env:LARP_MNK_BINDINGS)}
    return [GtaKeyboard.Keyboard]::Read($EngineExe,$RuntimeRoot,[bool]$EngineFeatures.enhanced,[string]$env:LARP_CONTROLS_INI)
}
function Keyboard-SourceZip {
    $zip=Join-Path $PSScriptRoot 'keyboard-source.zip'
    if(-not(Test-Path -LiteralPath $zip)){$zip=Join-Path $PSScriptRoot 'assets\kenney-input-prompts.zip'}
    return $zip
}
function Is-ExternalDxgiProxy([string]$Path){
    if(-not(Test-Path -LiteralPath $Path -PathType Leaf)){return $false}
    $item=Get-Item -LiteralPath $Path -Force -ErrorAction SilentlyContinue
    if(-not $item -or ($item.Attributes -band [IO.FileAttributes]::ReparsePoint)){return $false}
    try{
        $raw=[IO.File]::ReadAllBytes($Path)
        if($raw.Length -lt 256 -or $raw[0] -ne 0x4d -or $raw[1] -ne 0x5a){return $false}
        $pe=[BitConverter]::ToUInt32($raw,60)
        if($pe -lt 64 -or $pe+256 -gt $raw.Length){return $false}
        if([BitConverter]::ToUInt32($raw,[int]$pe) -ne 0x4550 -or [BitConverter]::ToUInt16($raw,[int]$pe+4) -ne 0x8664){return $false}
        if([BitConverter]::ToUInt16($raw,[int]$pe+24) -ne 0x20b){return $false}
        $ascii=[Text.Encoding]::ASCII.GetString($raw)
        if($ascii.Contains('LarpButtonIconsMarker')){return $false}
        return ($ascii.Contains('CreateDXGIFactory1') -or $ascii.Contains('Menyoo'))
    }catch{return $false}
}
function Check-Paths($p,$state,[bool]$AllowExternalDxgi=$false){
    foreach($key in @('Base','Backups','State','Profile','Runner','Launcher','Dxgi','Chain','Config','Art')){
        $path=$p[$key]
        $item=Get-Item -LiteralPath $path -Force -ErrorAction SilentlyContinue
        if($item -and ($item.Attributes -band [IO.FileAttributes]::ReparsePoint)){throw "Linked installer target is not supported: $path"}
    }
    if($state -and $state.installed){
        if($state.hashes.Art){if(-not(Test-Path -LiteralPath $p.Art) -or (Hash $p.Art) -ne $state.hashes.Art){throw 'Installed icon artwork changed or is missing.'}}
        elseif(Test-Path -LiteralPath $p.Art){throw 'An unrecognized icon artwork file exists.'}
        foreach($key in @('Dxgi','Config','Profile','Runner','Launcher')){
            if(-not(Test-Path -LiteralPath $p[$key] -PathType Leaf) -or (Hash $p[$key]) -ne $state.hashes.$key){
                if($key -eq 'Dxgi' -and $AllowExternalDxgi -and (-not(Test-Path -LiteralPath $p.Dxgi -PathType Leaf) -or (Is-ExternalDxgiProxy $p.Dxgi))){continue}
                throw "A managed file changed or is missing: $($p[$key]). Nothing was overwritten."
            }
        }
        if($state.originalDxgiHash -and -not $AllowExternalDxgi){
            if(-not(Test-Path -LiteralPath $p.Chain -PathType Leaf) -or (Hash $p.Chain) -ne $state.originalDxgiHash){throw 'The original DXGI mod chain changed; nothing was overwritten.'}
        }elseif(-not $AllowExternalDxgi -and (Test-Path -LiteralPath $p.Chain)){throw 'An unrecognized DXGI chain exists.'}
    }else{
        foreach($key in @('Chain','Config','Runner','Launcher','Profile','Art')){if(Test-Path -LiteralPath $p[$key]){throw "An unmanaged file already exists: $($p[$key])"}}
        if(-not $state -and (Test-Path -LiteralPath $p.Base) -and @(Get-ChildItem -LiteralPath $p.Base -Force).Count){throw 'The button-icons-mod folder contains unknown files.'}
        if((Test-Path -LiteralPath $p.Dxgi) -and [Text.Encoding]::ASCII.GetString([IO.File]::ReadAllBytes($p.Dxgi)).Contains('LarpButtonIconsMarker')){throw 'An icon-mod DLL exists without its installation record. Restore its original backup first.'}
    }
}
function Ensure-Closed{
    if(Get-Process -ErrorAction SilentlyContinue | Where-Object {$_.ProcessName -match '^(larp|darner)(-|$)'}){throw 'Close the running game before installing, changing or removing the icon mod.'}
}
function Inspect-Selection{
    Resolve-Selection;$p=Paths;$state=Read-State $p
    $supported=$false
    $message='Could not find game_scarlett_master.exe next to this engine. Click Select Game… to choose your GTA VI game executable.'
    if($GameExe -and (Test-Path -LiteralPath $GameExe -PathType Leaf)){
        $supported=(Hash $GameExe) -eq $KnownGameHash
        $message=if($supported){'GTA VI 1.0.2.1 verified. Choose your icon pack and click Install. Restart the game after changing packs.'}else{'This game executable does not match the supported 1.0.2.1 build. No files have been changed.'}
    }
    $dxgiChanged=$false;$dxgiExternalUpdate=$false
    if($state -and $state.installed){
        $expectedDxgi=$state.hashes.Dxgi
        if($expectedDxgi -and (-not(Test-Path -LiteralPath $p.Dxgi -PathType Leaf) -or (Hash $p.Dxgi) -ine $expectedDxgi)){
            $dxgiChanged=$true
            $dxgiExternalUpdate=(Test-Path -LiteralPath $p.Dxgi -PathType Leaf) -and (Is-ExternalDxgiProxy $p.Dxgi)
            $message+=if($dxgiExternalUpdate){' External dxgi.dll update detected (e.g. Menyoo) — click Re-install Icons to re-chain it.'}else{' dxgi.dll is missing or was modified outside this installer — click Re-install Icons to restore it.'}
        }else{$message+=" Installed choice: $($state.style)."}
    }
    $darnerSettings=$null;$inputModeSummary='';$inputModeWarning=''
    if($EngineFeatures.engineKind -eq 'darner'){
        $darnerSettings=Read-DarnerSettings $RuntimeRoot
        $inputModeSummary=$darnerSettings.summary
        $inputModeWarning=$darnerSettings.warning
    }elseif($EngineFeatures.nativeBindings){
        $inputModeSummary='Native Larp bindings.ini (LARP_MNK_BINDINGS — keyboard/mouse and controller coexist)'
    }elseif($EngineFeatures.enhanced){
        $inputModeSummary='Enhanced Larp controls.ini (LARP_CONTROLS=mnk)'
    }else{
        $inputModeSummary='Legacy Larp (controller packs only)'
    }
    $keyboard=Keyboard-Profile;$kbSource=Keyboard-SourceZip;$art=[GtaKeyboard.Keyboard]::Generate($keyboard,$kbSource,'text');$artIcons=[GtaKeyboard.Keyboard]::Generate($keyboard,$kbSource,'icons');$artPink=[GtaKeyboard.Keyboard]::Generate($keyboard,$kbSource,'pink');$artMint=[GtaKeyboard.Keyboard]::Generate($keyboard,$kbSource,'mint')
    $details=@{mode=$keyboard.mode;enhanced=$keyboard.enhanced;inputSchema=$keyboard.inputSchema;source=$keyboard.source;controlsPath=$keyboard.controlsPath;controlsSha256=$keyboard.controlsSha256;rows=$keyboard.rows;face=$art.face;controls=$art.controls;all=$art.all;faceIcons=$artIcons.face;controlsIcons=$artIcons.controls;allIcons=$artIcons.all;facePink=$artPink.face;controlsPink=$artPink.controls;allPink=$artPink.all;faceMint=$artMint.face;controlsMint=$artMint.controls;allMint=$artMint.all;inputModeSummary=$inputModeSummary;inputModeWarning=$inputModeWarning}
    $hasInputBackup=Test-Path -LiteralPath $p.InputManifest -PathType Leaf
    @{ok=$true;supported=$supported;engineKind=$EngineFeatures.engineKind;engineExe=$EngineExe;runtimeRoot=$RuntimeRoot;gameExe=$GameExe;keyboardProfile=$details;darnerSettings=$darnerSettings;inputModeSummary=$inputModeSummary;inputModeWarning=$inputModeWarning;hasInputBackup=$hasInputBackup;installed=[bool]($state -and $state.installed);dxgiChanged=$dxgiChanged;dxgiExternalUpdate=$dxgiExternalUpdate;installedStyle=if($state){$state.style}else{''};installedArtPack=if($state){$state.artPack}else{''};message=$message;launcher=$p.Launcher}
}
function Transaction($p,$plan){
    New-Item -ItemType Directory -Force -Path $p.Base,$p.Backups | Out-Null
    $backup=Join-Path $p.Backups ([DateTime]::UtcNow.ToString('yyyyMMdd-HHmmss-fffffff'))
    New-Item -ItemType Directory -Path $backup | Out-Null
    $before=@{}
    foreach($path in $plan.Keys){
        if(Test-Path -LiteralPath $path -PathType Leaf){$before[$path]=[IO.File]::ReadAllBytes($path);[IO.File]::WriteAllBytes((Join-Path $backup (Split-Path -Leaf $path)),$before[$path])}else{$before[$path]=$null}
    }
    try{
        foreach($path in $plan.Keys){
            if($null -eq $plan[$path]){if(Test-Path -LiteralPath $path){Remove-Item -LiteralPath $path -Force}}
            else{[IO.File]::WriteAllBytes($path,$plan[$path])}
        }
    }catch{
        $failure=$_
        foreach($path in $before.Keys){
            if($null -eq $before[$path]){if(Test-Path -LiteralPath $path){Remove-Item -LiteralPath $path -Force}}
            else{
                $equal=(Test-Path -LiteralPath $path) -and ([Convert]::ToBase64String([IO.File]::ReadAllBytes($path)) -eq [Convert]::ToBase64String($before[$path]))
                if(-not $equal){[IO.File]::WriteAllBytes($path,$before[$path])}
            }
        }
        throw $failure
    }
}
function Apply-Selection{
    if($Style -eq 'Keyboard' -and -not $ArtPack){$script:ArtPack='keyboard-pc'}
    $info=Inspect-Selection;if(-not $info.supported){throw $info.message}
    Ensure-Closed;$p=Paths;$state=Read-State $p;Check-Paths $p $state $true
    $dll=Join-Path $PSScriptRoot 'button-icons-dxgi.dll'
    if(-not(Test-Path -LiteralPath $dll)){$dll=Join-Path $PSScriptRoot 'payload\button-icons-dxgi.dll'}
    $manifestPath=Join-Path (Split-Path -Parent $dll) 'payload-manifest.json'
    if(-not(Test-Path -LiteralPath $dll) -or -not(Test-Path -LiteralPath $manifestPath)){throw 'Native icon-mod payload is missing. Use the complete portable folder or rebuild with Build-Native.ps1.'}
    $payload=Get-Content -LiteralPath $manifestPath -Raw | ConvertFrom-Json
    if((Hash $dll) -ne $payload.sha256 -or -not [Text.Encoding]::ASCII.GetString([IO.File]::ReadAllBytes($dll)).Contains('LarpButtonIconsMarker')){throw 'Native payload verification failed.'}
    $original=$null;$originalHash='';$originalBackup='';$rechainedExternal=$false
    if($state -and $state.installed){
        if((Test-Path -LiteralPath $p.Dxgi -PathType Leaf) -and (Hash $p.Dxgi) -ne $state.hashes.Dxgi -and (Is-ExternalDxgiProxy $p.Dxgi)){
            $original=[IO.File]::ReadAllBytes($p.Dxgi);$originalHash=Hash $p.Dxgi
            New-Item -ItemType Directory -Force -Path $p.Backups | Out-Null
            $originalBackup=Join-Path $p.Backups ('original-dxgi-'+[DateTime]::UtcNow.ToString('yyyyMMdd-HHmmss-fffffff')+'.dll')
            [IO.File]::WriteAllBytes($originalBackup,$original)
            if((Hash $originalBackup) -ne $originalHash){throw 'Updated external DXGI backup verification failed.'}
            $rechainedExternal=$true
        }else{
            $originalHash=$state.originalDxgiHash;$originalBackup=$state.originalBackup
        }
    }
    elseif(Test-Path -LiteralPath $p.Dxgi){
        $original=[IO.File]::ReadAllBytes($p.Dxgi);$originalHash=Hash $p.Dxgi
        New-Item -ItemType Directory -Force -Path $p.Backups | Out-Null
        $originalBackup=Join-Path $p.Backups ('original-dxgi-'+[DateTime]::UtcNow.ToString('yyyyMMdd-HHmmss-fffffff')+'.dll')
        [IO.File]::WriteAllBytes($originalBackup,$original)
        if((Hash $originalBackup) -ne $originalHash){throw 'Original DXGI backup verification failed.'}
    }
    $artBytes=$null
    $keyboard=$null
    $kbParsed=$null
    if($Style -eq 'Keyboard' -and $ArtPack){
        if($ArtPack -eq 'keyboard-auto'){$kbParsed=@{auto=$true;legacy=$false;mode='text';color='white'}}
        elseif($ArtPack -eq 'keyboard-white'){$kbParsed=@{auto=$false;legacy=$true;mode='text';color='white'}}
        elseif($ArtPack -eq 'keyboard-pc'){$kbParsed=@{auto=$false;legacy=$false;mode='text';color='white'}}
        elseif($ArtPack -eq 'keyboard-icons'){$kbParsed=@{auto=$false;legacy=$false;mode='icons';color='white'}}
        elseif($ArtPack -eq 'keyboard-pink'){$kbParsed=@{auto=$false;legacy=$false;mode='icons';color='pink'}}
        elseif($ArtPack -eq 'keyboard-mint'){$kbParsed=@{auto=$false;legacy=$false;mode='icons';color='mint'}}
        elseif($ArtPack -match '^keyboard-(pc|icons)-([a-z]+)$' -and [GtaKeyboard.Keyboard]::IsValidColor($Matches[2])){
            $kbParsed=@{auto=$false;legacy=$false;mode=$(if($Matches[1] -eq 'icons'){'icons'}else{'text'});color=$Matches[2]}
        }
    }
    if($kbParsed){
        $keyboard=Keyboard-Profile
        if(-not $kbParsed.auto -and -not $kbParsed.legacy -and -not $keyboard.enhanced){throw 'This engine lacks PC keyboard/mouse support (or bindings.ini is missing). Select a compatible Larp or Darner engine to install keyboard/mouse icons.'}
        if($kbParsed.legacy -and $keyboard.enhanced){throw 'This Enhanced engine uses PC bindings. Choose Auto or PC to generate matching icons.'}
        $generated=[GtaKeyboard.Keyboard]::Generate($keyboard,(Keyboard-SourceZip),$kbParsed.mode,$kbParsed.color);$artBytes=$generated.pack;$actual=$generated.sha256
    }elseif($ArtPack){
        Add-Type -AssemblyName System.IO.Compression.FileSystem
        $artZip=Join-Path $PSScriptRoot 'art-packs.zip'
        if(-not(Test-Path -LiteralPath $artZip)){$artZip=Join-Path $PSScriptRoot 'assets\art-packs.zip'}
        $zip=[IO.Compression.ZipFile]::OpenRead($artZip)
        try{
            $entry=$zip.GetEntry('catalog.json');$reader=[IO.StreamReader]::new($entry.Open());try{$catalog=$reader.ReadToEnd() | ConvertFrom-Json}finally{$reader.Dispose()}
            $choice=@($catalog | Where-Object {$_.id -ceq $ArtPack -and $_.family -ceq $Style})
            if($choice.Count -ne 1){throw 'The selected icon artwork is not in this release.'}
            $entry=$zip.GetEntry($ArtPack+'.bin');if(-not $entry -or $entry.Length -gt 4194304){throw 'Invalid artwork size.'}
            $memory=[IO.MemoryStream]::new();$stream=$entry.Open();try{$stream.CopyTo($memory);$artBytes=$memory.ToArray()}finally{$stream.Dispose();$memory.Dispose()}
            $sha=[Security.Cryptography.SHA256]::Create();try{$actual=[BitConverter]::ToString($sha.ComputeHash($artBytes)).Replace('-','')}finally{$sha.Dispose()}
            if($actual -ine $choice[0].sha256){throw 'Selected artwork checksum failed.'}
        }finally{$zip.Dispose()}
    }elseif($Style -eq 'Switch'){throw 'Choose the Solid or Outline Switch artwork pack.'}
    $profile=@{appId=$AppId;schema=2;engineKind=$EngineFeatures.engineKind;engineExe=$EngineExe;runtimeRoot=$RuntimeRoot;gameExe=$GameExe;style=$Style;artPack=$ArtPack;consoleProfile=$ConsoleProfile}
    if($keyboard){$profile.keyboardMode=$keyboard.mode;$profile.inputSchema=$keyboard.inputSchema;$profile.controlsPath=$keyboard.controlsPath;$profile.controlsSha256=$keyboard.controlsSha256}
    $plan=[ordered]@{}
    if($null -ne $original){$plan[$p.Chain]=$original}
    $nativeStyle=if($ArtPack){'Pack'}else{$Style}
    $plan[$p.Config]=Bytes ("; GTA VI Controller Icons - restart after changing packs.`r`nstyle=$nativeStyle`r`npack=$ArtPack`r`n")
    if($null -ne $artBytes){$plan[$p.Art]=$artBytes}elseif($state -and $state.hashes.Art){$plan[$p.Art]=$null}
    $plan[$p.Profile]=Bytes ($profile | ConvertTo-Json)
    $plan[$p.Runner]=[IO.File]::ReadAllBytes((Join-Path $PSScriptRoot 'Run-Larp-With-Icons.ps1'))
    $plan[$p.Launcher]=Bytes "@echo off`r`npowershell.exe -STA -NoProfile -ExecutionPolicy Bypass -File `"%~dp0button-icons-mod\Run-Larp-With-Icons.ps1`"`r`n"
    $plan[$p.Dxgi]=[IO.File]::ReadAllBytes($dll)
    $engineDir=Split-Path -Parent $EngineExe
    foreach($staleName in @('dxgi_chain.dll','dxgi_orig.dll','dxgi.dll.bak')){
        $stalePath=Join-Path $engineDir $staleName
        if((Test-Path -LiteralPath $stalePath -PathType Leaf) -and -not((Get-Item -LiteralPath $stalePath -Force).Attributes -band [IO.FileAttributes]::ReparsePoint) -and [Text.Encoding]::ASCII.GetString([IO.File]::ReadAllBytes($stalePath)).Contains('LarpButtonIconsMarker')){
            $plan[$stalePath]=$null
        }
    }
    $hashes=@{}
    foreach($key in @('Dxgi','Config','Profile','Runner','Launcher')){
        $hasher=[Security.Cryptography.SHA256]::Create()
        try{$hashes[$key]=[BitConverter]::ToString($hasher.ComputeHash([byte[]]$plan[$p[$key]])).Replace('-','')}finally{$hasher.Dispose()}
    }
    if($artBytes){$hashes.Art=$actual}
    $record=@{appId=$AppId;installed=$true;style=$Style;artPack=$ArtPack;hashes=$hashes;originalDxgiHash=$originalHash;originalBackup=$originalBackup;installedUtc=[DateTime]::UtcNow.ToString('o')}
    $plan[$p.State]=Bytes ($record | ConvertTo-Json -Depth 6)
    # Darner settings synchronization: disable Darner's own prompt renderer
    # (DARNER_PROMPTS=xbox) so it never conflicts with our DXGI artwork, and
    # enable DARNER_MNK=1 + DARNER_BINDINGS_ONLY=1 + CONTROLS=Auto when
    # installing Keyboard + Mouse so custom bindings work alongside controllers.
    if($EngineFeatures.engineKind -eq 'darner'){
        $dsPath=Join-Path $RuntimeRoot 'darner-settings.txt'
        $dsItem=Get-Item -LiteralPath $dsPath -Force -ErrorAction SilentlyContinue
        if($dsItem -and ($dsItem.Attributes -band [IO.FileAttributes]::ReparsePoint)){throw 'Linked darner-settings.txt is not supported.'}
        if((Test-Path -LiteralPath $dsPath -PathType Leaf) -or $Style -eq 'Keyboard'){
            $updates=[ordered]@{DARNER_PROMPTS='xbox'}
            if($Style -eq 'Keyboard'){
                $updates.DARNER_MNK='1'
                $updates.DARNER_BINDINGS_ONLY='1'
                $updates.DARNER_CONTROLS=''
            }
            $existingText=if(Test-Path -LiteralPath $dsPath -PathType Leaf){[IO.File]::ReadAllText($dsPath)}else{''}
            $updatedText=Update-DarnerSettingsText $existingText $updates
            if($updatedText -cne $existingText){
                Ensure-InputBackup $p 'darnerSettings' $dsPath
                $plan[$dsPath]=Bytes $updatedText
            }
        }
    }
    if($script:BindingEdit){
        if((Hash $script:BindingEdit.Path) -ine $script:BindingEdit.ExpectedHash){throw 'Bindings changed during editing. Reopen the editor before saving.'}
        Ensure-InputBackup $p 'bindings' $script:BindingEdit.Path
        $plan[$script:BindingEdit.Path]=$script:BindingEdit.Bytes
    }
    Transaction $p $plan
    $message="Installed $Style icons. Restart using your usual launcher. Use Restore Icons to undo the artwork mod. Your saves and shader caches are kept."
    if($keyboard -and $keyboard.mode -eq 'PC'){
        if($EngineFeatures.engineKind -eq 'darner'){
            $message='Installed Darner Keyboard + Mouse icons and enabled DARNER_MNK=1, DARNER_BINDINGS_ONLY=1, CONTROLS=Auto (controller coexistence kept) and DARNER_PROMPTS=xbox in darner-settings.txt. Restart with Launch-Darner-Official.cmd or Launch Game.'
        }else{
            $cfgName=if($keyboard.inputSchema -eq 'native-bindings'){'bindings.ini'}else{'controls.ini'}
            $message="Installed PC keyboard/mouse icons matched to your bindings. Use Launch-CNF.cmd or Launch Game to start. Reapply the pack after editing $cfgName."
        }
    }
    if($rechainedExternal){$message+=' Re-chained updated external dxgi.dll (e.g. Menyoo).'}
    @{ok=$true;supported=$true;installed=$true;engineKind=$EngineFeatures.engineKind;engineExe=$EngineExe;runtimeRoot=$RuntimeRoot;gameExe=$GameExe;launcher=$p.Launcher;message=$message}
}
function Save-Bindings{
    Resolve-Selection;Ensure-Closed
    if(-not($EngineFeatures.nativeBindings -or $EngineFeatures.darnerBindings)){throw 'The bindings editor supports native Larp and Darner bindings.ini.'}
    $current=Keyboard-Profile
    if($current.inputSchema -notin @('native-bindings','darner-bindings') -or -not $current.controlsPath){throw 'Select a runtime with an existing bindings.ini first.'}
    $target=[IO.Path]::GetFullPath($current.controlsPath)
    if([IO.Path]::GetExtension($target) -ine '.ini'){throw 'Only the selected bindings INI file can be edited.'}
    for($path=$target;$path;$path=Split-Path -Parent $path){
        $item=Get-Item -LiteralPath $path -Force
        if($item.Attributes -band [IO.FileAttributes]::ReparsePoint){throw 'The bindings path contains a link; select its actual runtime folder.'}
    }
    if($ExpectedBindingsHash -notmatch '^[a-fA-F0-9]{64}$' -or (Hash $target) -ine $ExpectedBindingsHash){throw 'Bindings changed since the editor opened. Reopen it before saving.'}
    if(-not $BindingsDraft -or -not(Test-Path -LiteralPath $BindingsDraft -PathType Leaf)){throw 'Missing bindings draft.'}
    $profile=if($EngineFeatures.darnerBindings){[GtaKeyboard.Keyboard]::Darner($BindingsDraft)}else{[GtaKeyboard.Keyboard]::Native($BindingsDraft)}
    $profile.controlsPath=$target;$profile.source=$target
    $script:BindingEdit=@{Path=$target;ExpectedHash=$ExpectedBindingsHash;Bytes=[IO.File]::ReadAllBytes($BindingsDraft);Profile=$profile}
    $script:Style='Keyboard';if(-not $ArtPack -or $ArtPack -notlike 'keyboard-*'){$script:ArtPack='keyboard-pc'}
    $result=Apply-Selection
    $result.message='Bindings saved and matching keyboard/mouse icons installed. Original bindings/settings are backed up separately (use Restore Input Settings to revert them). Restart the game to use the changes.'
    return $result
}
function Restore-Input{
    Resolve-Selection;Ensure-Closed;$p=Paths
    if(-not(Test-Path -LiteralPath $p.InputManifest -PathType Leaf)){throw 'No saved input settings or bindings backup exists for this engine.'}
    $manifest=Get-Content -LiteralPath $p.InputManifest -Raw | ConvertFrom-Json
    if($manifest.appId -ne $AppId){throw 'Unrecognized input backup record; no files were changed.'}
    $plan=[ordered]@{}
    $restoredNames=New-Object System.Collections.Generic.List[string]
    $backupRoot=([IO.Path]::GetFullPath($p.InputBackups).TrimEnd('\')+'\')
    foreach($prop in $manifest.files.PSObject.Properties){
        $entry=$prop.Value
        $target=[IO.Path]::GetFullPath([string]$entry.target)
        $item=Get-Item -LiteralPath $target -Force -ErrorAction SilentlyContinue
        if($item -and ($item.Attributes -band [IO.FileAttributes]::ReparsePoint)){throw "Linked input target is not supported: $target"}
        if([bool]$entry.existed){
            $bak=[IO.Path]::GetFullPath([string]$entry.backup)
            if(-not $bak.StartsWith($backupRoot,[StringComparison]::OrdinalIgnoreCase)){throw 'Input backup is outside the mod backup folder.'}
            $bakItem=Get-Item -LiteralPath $bak -Force
            if(($bakItem.Attributes -band [IO.FileAttributes]::ReparsePoint) -or (Hash $bak) -ine [string]$entry.sha256){throw 'Input backup checksum verification failed.'}
            $plan[$target]=[IO.File]::ReadAllBytes($bak)
        }else{
            $plan[$target]=$null
        }
        $restoredNames.Add((Split-Path -Leaf $target))
    }
    if($plan.Count -eq 0){throw 'Input backup manifest is empty.'}
    Transaction $p $plan
    @{ok=$true;restored=$restoredNames;message=("Restored original input files ("+($restoredNames -join ', ')+"). Installed icon artwork was left untouched; reapply Keyboard + Mouse if you want icons regenerated to match.")}
}
function Remove-Selection{
    Resolve-Selection;Ensure-Closed;$p=Paths;$state=Read-State $p
    if(-not $state -or -not $state.installed){return @{ok=$true;installed=$false;message='No installed icon mod found.'}}
    $externalDxgi=(Test-Path -LiteralPath $p.Dxgi -PathType Leaf) -and (Is-ExternalDxgiProxy $p.Dxgi)
    Check-Paths $p $state $externalDxgi
    $plan=[ordered]@{}
    if($state.originalDxgiHash){
        $original=[IO.Path]::GetFullPath([string]$state.originalBackup)
        if(-not $original.StartsWith(([IO.Path]::GetFullPath($p.Backups).TrimEnd('\')+'\'),[StringComparison]::OrdinalIgnoreCase)){throw 'Original backup is outside the mod backup folder.'}
        $item=Get-Item -LiteralPath $original -Force
        if(($item.Attributes -band [IO.FileAttributes]::ReparsePoint) -or (Hash $original) -ne $state.originalDxgiHash){throw 'Original DXGI backup verification failed.'}
        if(-not $externalDxgi){$plan[$p.Dxgi]=[IO.File]::ReadAllBytes($original)}
    }else{$plan[$p.Dxgi]=$null}
    foreach($key in @('Chain','Config','Profile','Runner','Launcher','Art')){$plan[$p[$key]]=$null}
    $state.installed=$false;$plan[$p.State]=Bytes ($state | ConvertTo-Json -Depth 6)
    Transaction $p $plan
    @{ok=$true;installed=$false;message=if($externalDxgi){'Icon artwork removed. The current recognized Menyoo dxgi.dll was preserved; the stale icon chain and icon files were removed. Edited bindings and input settings were kept.'}else{'Icon artwork removed and original DXGI/Menyoo restored exactly. Edited bindings and input settings were kept (use Restore Input Settings to revert those separately).'}}
}
function Force-Remove-Selection{
    Resolve-Selection;Ensure-Closed;$p=Paths;$state=Read-State $p
    if(-not $state -or -not $state.installed){return @{ok=$true;installed=$false;message='No installed icon mod found.'}}
    New-Item -ItemType Directory -Force -Path $p.Backups | Out-Null
    $stamp=(Get-Date).ToUniversalTime().ToString('yyyyMMdd-HHmmss')
    $preserved=@()
    foreach($source in @($p.Dxgi,$p.Chain)){if((Test-Path -LiteralPath $source -PathType Leaf) -and -not ((Get-Item -LiteralPath $source -Force).Attributes -band [IO.FileAttributes]::ReparsePoint)){$target=Join-Path $p.Backups ('force-preserved-'+$stamp+'-'+[IO.Path]::GetFileName($source));[IO.File]::Copy($source,$target,$false);$preserved+=[IO.Path]::GetFileName($target)}}
    $plan=[ordered]@{};foreach($key in @('Dxgi','Chain','Config','Profile','Runner','Launcher','Art')){$plan[$p[$key]]=$null};$state.installed=$false;$plan[$p.State]=Bytes ($state | ConvertTo-Json -Depth 6);Transaction $p $plan
    @{ok=$true;installed=$false;message=('Forced icon removal completed. Existing DXGI/proxy files were preserved in the installer backup folder ('+($preserved -join ', ')+'). Reinstall Menyoo or the other proxy if needed.')}
}
function Pick-Exe([string]$Title,[string]$Filter){
    Add-Type -AssemblyName System.Windows.Forms
    $dialog=[Windows.Forms.OpenFileDialog]::new();$dialog.Title=$Title;$dialog.Filter=$Filter
    try{if($dialog.ShowDialog() -eq 'OK'){return $dialog.FileName};return ''}finally{$dialog.Dispose()}
}
try{
    if($Interactive){
        Write-Host 'GTA VI Button Icons - actual in-game artwork replacement'
        if(-not $EngineExe){$script:EngineExe=Pick-Exe 'Choose larp.exe / darner.exe' 'Windows engine (*.exe)|*.exe'}
        if(-not $EngineExe){exit 0}
        Resolve-Selection
        if(-not $GameExe -or -not(Test-Path -LiteralPath $GameExe)){$script:GameExe=Pick-Exe 'Choose game_scarlett_master.exe' 'Game executable|game_scarlett_master.exe'}
        Write-Host "Runtime: $RuntimeRoot"
        switch(Read-Host '1 Xbox original, 2 PlayStation, 3 Keyboard key caps, R Remove icons, I Restore input settings, Enter Cancel'){
            '1'{$script:Style='Xbox';$Action='Apply'}'2'{$script:Style='PlayStation';$Action='Apply'}'3'{$script:Style='Keyboard';$Action='Apply'}'R'{$Action='Remove'}'I'{$Action='RestoreInput'}default{exit 0}
        }
    }
    $result=switch($Action){'Inspect'{Inspect-Selection}'Apply'{Apply-Selection}'Remove'{Remove-Selection}'ForceRemove'{Force-Remove-Selection}'SaveBindings'{Save-Bindings}'RestoreInput'{Restore-Input}}
    $result | ConvertTo-Json -Depth 7 -Compress
    if($Interactive){Read-Host 'Press Enter to close' | Out-Null}
}catch{
    @{ok=$false;message=$_.Exception.Message} | ConvertTo-Json -Compress
    if($Interactive){Read-Host 'Press Enter to close' | Out-Null};exit 1
}
