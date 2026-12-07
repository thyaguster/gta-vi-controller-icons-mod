param(
    [ValidateSet('Inspect','Apply','Remove','SaveBindings')][string]$Action='Inspect',
    [string]$EngineExe='',[string]$RuntimeRoot='',[string]$GameExe='',
    [ValidateSet('Xbox','PlayStation','Switch','Keyboard')][string]$Style='Xbox',
    [ValidatePattern('^([a-z]+-[a-z]+)?$')][string]$ArtPack='',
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
function Native-Engine([string]$Path){
    if(-not(Test-Path -LiteralPath $Path -PathType Leaf)){throw 'Choose the larp engine executable, not its launcher.'}
    $s=[IO.File]::OpenRead($Path)
    try{
        $b=[IO.BinaryReader]::new($s)
        if($s.Length -lt 256 -or $b.ReadUInt16() -ne 0x5a4d){throw 'Not a Windows executable.'}
        $s.Position=60;$pe=$b.ReadUInt32()
        if($pe -lt 64 -or $pe+256 -gt $s.Length){throw 'Invalid executable header.'}
        $s.Position=$pe
        if($b.ReadUInt32() -ne 0x4550 -or $b.ReadUInt16() -ne 0x8664){throw 'A Windows x64 larp engine is required.'}
        $s.Position=$pe+24
        if($b.ReadUInt16() -ne 0x20b){throw 'A native x64 engine is required.'}
        $s.Position=$pe+24+112+14*8
        if($b.ReadUInt32() -ne 0){throw 'Choose larp.exe or larp-menyoo.exe, not a .NET launcher.'}
        $s.Position=0;$buffer=New-Object byte[] 131072;$tail='';$found=@{}
        while(($n=$s.Read($buffer,0,$buffer.Length)) -gt 0){
            $text=$tail+[Text.Encoding]::ASCII.GetString($buffer,0,$n)
            foreach($key in @('LARP_CACHE_DIR','LARP_DATA_DIR','LARP_CONTROLS','LARP_CONTROLS_INI','LARP_MOUSE_CAMERA','LARP_MNK_BINDINGS','DARNER_CACHE_DIR','DARNER_DATA_DIR','DARNER_HOME','DARNER_MNK','DARNER_MNK_BINDINGS')){if($text.Contains($key)){$found[$key]=$true}}
            $tail=$text.Substring([Math]::Max(0,$text.Length-64))
        }
        $isLarp=[bool]($found.LARP_CACHE_DIR -and $found.LARP_DATA_DIR)
        $isDarner=[bool]($found.DARNER_CACHE_DIR -and $found.DARNER_DATA_DIR)
        if(-not($isLarp -or $isDarner)){throw 'This executable is not a recognized Larp or Darner engine.'}
        return @{
            engineKind=if($isDarner){'darner'}else{'larp'}
            darnerBindings=[bool]($isDarner -and $found.DARNER_MNK_BINDINGS)
            nativeBindings=[bool]((-not $isDarner) -and $found.LARP_MNK_BINDINGS)
            enhanced=[bool](($isDarner -and $found.DARNER_MNK_BINDINGS) -or ((-not $isDarner) -and ($found.LARP_MNK_BINDINGS -or ($found.LARP_CONTROLS -and $found.LARP_CONTROLS_INI -and $found.LARP_MOUSE_CAMERA))))
        }
    }finally{$s.Dispose()}
}
function Resolve-Selection{
    $script:EngineFeatures=Native-Engine $EngineExe
    $script:EngineExe=[IO.Path]::GetFullPath($EngineExe)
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
    $script:RuntimeRoot=[IO.Path]::GetFullPath($RuntimeRoot)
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
    if($GameExe){$script:GameExe=[IO.Path]::GetFullPath($GameExe)}
}
function Paths{
    $engine=Split-Path -Parent $EngineExe;$base=Join-Path $engine 'button-icons-mod'
    @{Base=$base;Backups=(Join-Path $base 'backups');State=(Join-Path $base 'installed.json');Profile=(Join-Path $base 'settings.json');Runner=(Join-Path $base 'Run-Larp-With-Icons.ps1');Launcher=(Join-Path $engine 'Launch-Larp-Button-Icons.cmd');Dxgi=(Join-Path $engine 'dxgi.dll');Chain=(Join-Path $engine 'button-icons-chain.dll');Config=(Join-Path $engine 'larp-button-icons.ini');Art=(Join-Path $engine 'larp-button-icons.art')}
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
function Check-Paths($p,$state){
    foreach($path in $p.Values){
        $item=Get-Item -LiteralPath $path -Force -ErrorAction SilentlyContinue
        if($item -and ($item.Attributes -band [IO.FileAttributes]::ReparsePoint)){throw "Linked installer target is not supported: $path"}
    }
    if($state -and $state.installed){
        if($state.hashes.Art){if(-not(Test-Path -LiteralPath $p.Art) -or (Hash $p.Art) -ne $state.hashes.Art){throw 'Installed icon artwork changed or is missing.'}}
        elseif(Test-Path -LiteralPath $p.Art){throw 'An unrecognized icon artwork file exists.'}
        foreach($key in @('Dxgi','Config','Profile','Runner','Launcher')){
            if(-not(Test-Path -LiteralPath $p[$key] -PathType Leaf) -or (Hash $p[$key]) -ne $state.hashes.$key){throw "A managed file changed or is missing: $($p[$key]). Nothing was overwritten."}
        }
        if($state.originalDxgiHash){
            if(-not(Test-Path -LiteralPath $p.Chain -PathType Leaf) -or (Hash $p.Chain) -ne $state.originalDxgiHash){throw 'The original DXGI mod chain changed; nothing was overwritten.'}
        }elseif(Test-Path -LiteralPath $p.Chain){throw 'An unrecognized DXGI chain exists.'}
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
    $message='Choose game_scarlett_master.exe to verify the supported game build. This installer installs an actual artwork-replacement DLL; native LARP_PROMPTS support is not required.'
    if($GameExe -and (Test-Path -LiteralPath $GameExe -PathType Leaf)){
        $supported=(Hash $GameExe) -eq $KnownGameHash
        $message=if($supported){'GTA VI 1.0.2.1 verified. Choose your icon pack and click Install. Restart the game after changing packs.'}else{'This game executable does not match the supported 1.0.2.1 build. No files have been changed.'}
    }
    if($state -and $state.installed){$message+=" Installed choice: $($state.style)."}
    $keyboard=Keyboard-Profile;$art=[GtaKeyboard.Keyboard]::Generate($keyboard,(Keyboard-SourceZip))
    $details=@{mode=$keyboard.mode;enhanced=$keyboard.enhanced;inputSchema=$keyboard.inputSchema;source=$keyboard.source;controlsPath=$keyboard.controlsPath;controlsSha256=$keyboard.controlsSha256;rows=$keyboard.rows;face=$art.face;controls=$art.controls;all=$art.all}
    @{ok=$true;supported=$supported;engineKind=$EngineFeatures.engineKind;engineExe=$EngineExe;runtimeRoot=$RuntimeRoot;gameExe=$GameExe;keyboardProfile=$details;installed=[bool]($state -and $state.installed);installedStyle=if($state){$state.style}else{''};installedArtPack=if($state){$state.artPack}else{''};message=$message;launcher=$p.Launcher}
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
    Ensure-Closed;$p=Paths;$state=Read-State $p;Check-Paths $p $state
    $dll=Join-Path $PSScriptRoot 'button-icons-dxgi.dll'
    if(-not(Test-Path -LiteralPath $dll)){$dll=Join-Path $PSScriptRoot 'payload\button-icons-dxgi.dll'}
    $manifestPath=Join-Path (Split-Path -Parent $dll) 'payload-manifest.json'
    if(-not(Test-Path -LiteralPath $dll) -or -not(Test-Path -LiteralPath $manifestPath)){throw 'Native icon-mod payload is missing. Use the complete portable folder or rebuild with Build-Native.ps1.'}
    $payload=Get-Content -LiteralPath $manifestPath -Raw | ConvertFrom-Json
    if((Hash $dll) -ne $payload.sha256 -or -not [Text.Encoding]::ASCII.GetString([IO.File]::ReadAllBytes($dll)).Contains('LarpButtonIconsMarker')){throw 'Native payload verification failed.'}
    $original=$null;$originalHash='';$originalBackup=''
    if($state -and $state.installed){$originalHash=$state.originalDxgiHash;$originalBackup=$state.originalBackup}
    elseif(Test-Path -LiteralPath $p.Dxgi){
        $original=[IO.File]::ReadAllBytes($p.Dxgi);$originalHash=Hash $p.Dxgi
        New-Item -ItemType Directory -Force -Path $p.Backups | Out-Null
        $originalBackup=Join-Path $p.Backups ('original-dxgi-'+[DateTime]::UtcNow.ToString('yyyyMMdd-HHmmss-fffffff')+'.dll')
        [IO.File]::WriteAllBytes($originalBackup,$original)
        if((Hash $originalBackup) -ne $originalHash){throw 'Original DXGI backup verification failed.'}
    }
    $artBytes=$null
    $keyboard=$null
    if($Style -eq 'Keyboard' -and $ArtPack -in @('keyboard-auto','keyboard-pc','keyboard-white')){
        $keyboard=Keyboard-Profile
        if($ArtPack -eq 'keyboard-pc' -and -not $keyboard.enhanced){throw 'This engine lacks PC keyboard/mouse support (or bindings.ini is missing). Select a compatible Larp or Darner engine to install keyboard/mouse icons.'}
        if($ArtPack -eq 'keyboard-white' -and $keyboard.enhanced){throw 'This Enhanced engine uses PC bindings. Choose Auto or PC to generate matching icons.'}
        $generated=[GtaKeyboard.Keyboard]::Generate($keyboard,(Keyboard-SourceZip));$artBytes=$generated.pack;$actual=$generated.sha256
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
    $hashes=@{}
    foreach($key in @('Dxgi','Config','Profile','Runner','Launcher')){
        $hasher=[Security.Cryptography.SHA256]::Create()
        try{$hashes[$key]=[BitConverter]::ToString($hasher.ComputeHash([byte[]]$plan[$p[$key]])).Replace('-','')}finally{$hasher.Dispose()}
    }
    if($artBytes){$hashes.Art=$actual}
    $record=@{appId=$AppId;installed=$true;style=$Style;artPack=$ArtPack;hashes=$hashes;originalDxgiHash=$originalHash;originalBackup=$originalBackup;installedUtc=[DateTime]::UtcNow.ToString('o')}
    $plan[$p.State]=Bytes ($record | ConvertTo-Json -Depth 6)
    if($script:BindingEdit){
        if((Hash $script:BindingEdit.Path) -ine $script:BindingEdit.ExpectedHash){throw 'Bindings changed during editing. Reopen the editor before saving.'}
        $plan[$script:BindingEdit.Path]=$script:BindingEdit.Bytes
    }
    Transaction $p $plan
    $message="Installed $Style icons. Restart using your usual launcher. Use Restore Original to undo the installation. Your saves and shader caches are kept."
    if($keyboard -and $keyboard.mode -eq 'PC'){
        $cfgName=if($keyboard.inputSchema -in @('native-bindings','darner-bindings')){'bindings.ini'}else{'controls.ini'}
        $message="Installed PC keyboard/mouse icons matched to your bindings. Use Launch Game to start in keyboard/mouse mode. Reapply the pack after editing $cfgName."
    }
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
    $script:Style='Keyboard';$script:ArtPack='keyboard-pc'
    $result=Apply-Selection
    $result.message='Bindings saved and matching keyboard/mouse icons installed. Original bindings are backed up beside the engine. Restart the game to use the changes.'
    return $result
}
function Remove-Selection{
    Resolve-Selection;Ensure-Closed;$p=Paths;$state=Read-State $p
    if(-not $state -or -not $state.installed){return @{ok=$true;installed=$false;message='No installed icon mod found.'}}
    Check-Paths $p $state
    $plan=[ordered]@{}
    if($state.originalDxgiHash){
        $original=[IO.Path]::GetFullPath([string]$state.originalBackup)
        if(-not $original.StartsWith(([IO.Path]::GetFullPath($p.Backups).TrimEnd('\')+'\'),[StringComparison]::OrdinalIgnoreCase)){throw 'Original backup is outside the mod backup folder.'}
        $item=Get-Item -LiteralPath $original -Force
        if(($item.Attributes -band [IO.FileAttributes]::ReparsePoint) -or (Hash $original) -ne $state.originalDxgiHash){throw 'Original DXGI backup verification failed.'}
        $plan[$p.Dxgi]=[IO.File]::ReadAllBytes($original)
    }else{$plan[$p.Dxgi]=$null}
    foreach($key in @('Chain','Config','Profile','Runner','Launcher','Art')){$plan[$p[$key]]=$null}
    $state.installed=$false;$plan[$p.State]=Bytes ($state | ConvertTo-Json -Depth 6)
    Transaction $p $plan
    @{ok=$true;installed=$false;message='Icon mod removed. Original DXGI/Menyoo restored exactly. Backups and diagnostic log were kept.'}
}
function Pick-Exe([string]$Title,[string]$Filter){
    Add-Type -AssemblyName System.Windows.Forms
    $dialog=[Windows.Forms.OpenFileDialog]::new();$dialog.Title=$Title;$dialog.Filter=$Filter
    try{if($dialog.ShowDialog() -eq 'OK'){return $dialog.FileName};return ''}finally{$dialog.Dispose()}
}
try{
    if($Interactive){
        Write-Host 'Larp Button Icons - actual in-game artwork replacement'
        if(-not $EngineExe){$script:EngineExe=Pick-Exe 'Choose larp.exe / larp-menyoo.exe' 'Windows engine (*.exe)|*.exe'}
        if(-not $EngineExe){exit 0}
        Resolve-Selection
        if(-not $GameExe -or -not(Test-Path -LiteralPath $GameExe)){$script:GameExe=Pick-Exe 'Choose game_scarlett_master.exe' 'Game executable|game_scarlett_master.exe'}
        Write-Host "Runtime: $RuntimeRoot"
        switch(Read-Host '1 Xbox original, 2 PlayStation, 3 Keyboard key caps, R Remove, Enter Cancel'){
            '1'{$script:Style='Xbox';$Action='Apply'}'2'{$script:Style='PlayStation';$Action='Apply'}'3'{$script:Style='Keyboard';$Action='Apply'}'R'{$Action='Remove'}default{exit 0}
        }
    }
    $result=switch($Action){'Inspect'{Inspect-Selection}'Apply'{Apply-Selection}'Remove'{Remove-Selection}'SaveBindings'{Save-Bindings}}
    $result | ConvertTo-Json -Depth 7 -Compress
    if($Interactive){Read-Host 'Press Enter to close' | Out-Null}
}catch{
    @{ok=$false;message=$_.Exception.Message} | ConvertTo-Json -Compress
    if($Interactive){Read-Host 'Press Enter to close' | Out-Null};exit 1
}
