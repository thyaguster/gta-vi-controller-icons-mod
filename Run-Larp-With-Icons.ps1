param([switch]$CheckOnly)
$ErrorActionPreference='Stop'
if($PSVersionTable.PSEdition -eq 'Desktop'){
    $env:PSModulePath=(Join-Path $PSHOME 'Modules')+';'+(Join-Path $env:ProgramFiles 'WindowsPowerShell\Modules')
}
try {
    $cfg=Get-Content -LiteralPath (Join-Path $PSScriptRoot 'settings.json') -Raw | ConvertFrom-Json
    if($cfg.appId -ne 'larp-button-icons-mod-v2' -or $cfg.style -notin @('Xbox','PlayStation','Switch','Keyboard') -or $cfg.consoleProfile -notin @('series-x','series-s')){throw 'Invalid button-icons profile.'}
    foreach($path in @($cfg.engineExe,$cfg.gameExe)){if(-not(Test-Path -LiteralPath $path -PathType Leaf)){throw "Missing file: $path"}}
    if(-not(Test-Path -LiteralPath $cfg.runtimeRoot -PathType Container)){throw 'Runtime folder is missing.'}
    # The installed native mod redraws the artwork itself. Disable a newer
    # engine's built-in renderer so the movie is not redrawn twice.
    $isDarner=($cfg.PSObject.Properties['engineKind'] -and $cfg.engineKind -eq 'darner') -or ($cfg.PSObject.Properties['inputSchema'] -and $cfg.inputSchema -eq 'darner-bindings')
    if($isDarner){
        $darnerLauncherLayout=(Test-Path -LiteralPath (Join-Path $cfg.runtimeRoot 'saves') -PathType Container) -or (Test-Path -LiteralPath (Join-Path $cfg.runtimeRoot 'darner-settings.txt') -PathType Leaf)
        $cacheDir=if($darnerLauncherLayout){Join-Path $cfg.runtimeRoot 'cache\darner'}else{Join-Path $cfg.runtimeRoot 'cache'}
        $dataDir=if($darnerLauncherLayout){Join-Path $cfg.runtimeRoot 'saves'}else{Join-Path $cfg.runtimeRoot 'data'}
        $values=[ordered]@{DARNER_PROMPTS='xbox';DARNER_HOME=$cfg.runtimeRoot;DARNER_CACHE_DIR=$cacheDir;DARNER_DATA_DIR=$dataDir;DARNER_GAME_DIR=(Split-Path -Parent $cfg.gameExe)}
        $arguments=@('play',$cfg.gameExe,'--set','DARNER_PROMPTS=xbox')
        if($cfg.style -eq 'Keyboard' -and $cfg.keyboardMode -eq 'PC'){
            if(-not $cfg.controlsPath){throw 'Darner requires bindings.ini. Reapply the keyboard icon pack.'}
            if(-not(Test-Path -LiteralPath $cfg.controlsPath)){throw 'The selected bindings.ini is missing. Reapply the keyboard icon pack.'}
            if((Get-FileHash -LiteralPath $cfg.controlsPath).Hash -ine $cfg.controlsSha256){throw 'Your bindings.ini changed. Reapply the keyboard pack in the icon installer to update its labels.'}
            $values.DARNER_MNK='1'
            $values.DARNER_BINDINGS_ONLY='1'
            $values.DARNER_MNK_BINDINGS=$cfg.controlsPath
            $arguments+=@('--set','DARNER_MNK=1','--set','DARNER_BINDINGS_ONLY=1','--set','DARNER_CONTROLS=','--set',('DARNER_MNK_BINDINGS='+$cfg.controlsPath))
        }
    }else{
        $values=[ordered]@{LARP_PROMPTS='xbox';LARP_CACHE_DIR=(Join-Path $cfg.runtimeRoot 'cache');LARP_DATA_DIR=(Join-Path $cfg.runtimeRoot 'data')}
        if($cfg.style -eq 'Keyboard' -and $cfg.keyboardMode -eq 'PC'){
            $native=$cfg.PSObject.Properties['inputSchema'] -and $cfg.inputSchema -eq 'native-bindings'
            if(-not $native){$values.LARP_CONTROLS='mnk'}
            if($cfg.controlsPath){
                if(-not(Test-Path -LiteralPath $cfg.controlsPath)){throw 'The selected controls.ini is missing. Reapply the keyboard icon pack.'}
                if((Get-FileHash -LiteralPath $cfg.controlsPath).Hash -ine $cfg.controlsSha256){throw 'Your controls.ini changed. Reapply the keyboard pack in the icon installer to update its labels.'}
                if($native){
                    $values.LARP_MNK_BINDINGS=$cfg.controlsPath
                }else{$values.LARP_CONTROLS_INI=$cfg.controlsPath}
            }else{
                if($native){throw 'Native Larp requires bindings.ini. Reapply the keyboard icon pack.'}
                $bin=Split-Path -Parent $cfg.engineExe;$parent=Split-Path -Parent $bin
                foreach($path in @($env:LARP_CONTROLS_INI,(Join-Path $parent 'controls.ini'),(Join-Path $parent 'data\7952987A\controls.ini'),(Join-Path $bin 'controls.ini'),(Join-Path $cfg.runtimeRoot 'controls.ini'))){
                    if($path -and (Test-Path -LiteralPath $path -PathType Leaf)){throw 'A new controls.ini was found. Reapply the keyboard icon pack so its labels match.'}
                }
            }
        }
        $engineDir=Split-Path -Parent $cfg.engineExe
        foreach($pair in @(@('LARP_DLSS_PATH','dlss'),@('LARP_FSR_PATH','fsr'),@('LARP_SHADER_REPLACE','shader-replace'))){
            foreach($base in @((Join-Path $cfg.runtimeRoot 'bin'),$engineDir)){$path=Join-Path $base $pair[1];if(Test-Path -LiteralPath $path -PathType Container){$values[$pair[0]]=$path;break}}
        }
        # Existing optional Menyoo installation remains usable. A matching private
        # bridge is enabled only when both the selected engine and DLL expose it.
        $dxgi=Join-Path $engineDir 'button-icons-chain.dll'
        if(Test-Path -LiteralPath $dxgi){
            $dllText=[Text.Encoding]::ASCII.GetString([IO.File]::ReadAllBytes($dxgi))
            if($dllText.Contains('Menyoo')){
                $values.MENYOO_DX12='1';$values.MENYOO_DX12_LIVE_HOOKS='1';$values.MENYOO_DX12_DIR=Join-Path $engineDir 'menyooStuff'
                if($dllText.Contains('MenyooDX12CaptureInputV1')){
                    $engineText=[Text.Encoding]::ASCII.GetString([IO.File]::ReadAllBytes($cfg.engineExe))
                    if($engineText.Contains('LARP_MENYOO_INPUT_CAPTURE')){$values.LARP_MENYOO_INPUT_CAPTURE='1'}
                }
            }
        }
        $arguments=@('run',$cfg.gameExe,'--console',$cfg.consoleProfile,'--execute')
        $options=Join-Path $cfg.runtimeRoot 'options.ini'
        if(Test-Path -LiteralPath $options){
            foreach($line in Get-Content -LiteralPath $options){
                if($line -match '^\s*frame_rate\s*=\s*(30|40|60)\s*(?:[;#].*)?$'){$values.LARP_FRAME_RATE=$Matches[1]}
                if($line -match '^\s*stream_budget\s*=\s*([1-9][0-9]{0,6})\s*(?:[;#].*)?$'){$arguments+=@('--stream-budget',$Matches[1])}
            }
        }
    }
    if($CheckOnly){@{engine=$cfg.engineExe;workingDirectory=$cfg.runtimeRoot;arguments=$arguments;environment=$values} | ConvertTo-Json -Depth 6;exit 0}
    if(Get-Process -ErrorAction SilentlyContinue | Where-Object {$_.ProcessName -match '^(larp|darner)(-|$)'}){throw 'Close the running game/runner before starting this profile.'}
    # Respect existing NVIDIA-profile preflight check when available.
    $nvChecker='C:\Scripts\gta-vi\tools\Ensure-NvidiaProfile.ps1'
    if(Test-Path -LiteralPath $nvChecker -PathType Leaf){
        & powershell.exe -NoProfile -ExecutionPolicy Bypass -File $nvChecker -EngineExe $cfg.engineExe -Kind $(if($isDarner){'Darner'}else{'Larp'})
        if($LASTEXITCODE -ne 0){throw 'NVIDIA profile setup was not completed. The game was not started.'}
    }
    foreach($key in $values.Keys){Set-Item -LiteralPath "env:$key" -Value $values[$key]}
    $logs=Join-Path $cfg.runtimeRoot 'logs';New-Item -ItemType Directory -Path $logs -Force | Out-Null
    $log=Join-Path $logs ('button-icons-'+[DateTime]::Now.ToString('yyyyMMdd-HHmmss')+'.log')
    Set-Location -LiteralPath $cfg.runtimeRoot
    # Windows PowerShell wraps native stderr as ErrorRecord objects. Engine
    # diagnostics on stderr must not terminate a successful game launch.
    $previousErrorPreference=$ErrorActionPreference
    try{
        $ErrorActionPreference='Continue'
        & $cfg.engineExe @arguments 2>&1 | ForEach-Object { "$_" } | Tee-Object -FilePath $log
    }finally{$ErrorActionPreference=$previousErrorPreference}
    if($LASTEXITCODE -ne 0){throw "The engine exited with code $LASTEXITCODE. See $log"}
}catch{
    Write-Error -ErrorAction Continue $_.Exception.Message
    if(-not $CheckOnly){
        Add-Type -AssemblyName System.Windows.Forms
        [Windows.Forms.MessageBox]::Show($_.Exception.Message,'GTA VI Button Icons') | Out-Null
    }
    exit 1
}
