param([string]$Library=(Join-Path $PSScriptRoot 'payload\KeyboardArt.dll'))
$ErrorActionPreference='Stop'
Add-Type -AssemblyName System.Drawing
Add-Type -AssemblyName System.IO.Compression
Add-Type -AssemblyName System.IO.Compression.FileSystem
[Reflection.Assembly]::Load([IO.File]::ReadAllBytes($Library)) | Out-Null
$path=Join-Path $PSScriptRoot 'assets\art-packs.zip'
$source=Join-Path $PSScriptRoot 'assets\kenney-input-prompts.zip'
$zip=[IO.Compression.ZipFile]::Open($path,[IO.Compression.ZipArchiveMode]::Update)
try{
    $reader=[IO.StreamReader]::new($zip.GetEntry('catalog.json').Open());try{$catalog=$reader.ReadToEnd() | ConvertFrom-Json}finally{$reader.Dispose()}
    $catalog=@($catalog | Where-Object {$_.id -notin @('keyboard-auto','keyboard-pc','keyboard-icons','keyboard-vice','keyboard-dark')})
    foreach($entry in $catalog){if($entry.id -eq 'keyboard-white'){$entry.label='Legacy'}}
    foreach($id in @('keyboard-auto','keyboard-pc','keyboard-icons','keyboard-vice','keyboard-dark')){
        $profile=if($id -in @('keyboard-pc','keyboard-icons','keyboard-vice','keyboard-dark')){[GtaKeyboard.Keyboard]::Pc('')}else{[GtaKeyboard.Keyboard]::Legacy()}
        $theme=switch($id){'keyboard-icons'{ 'icons' }'keyboard-vice'{ 'vice' }'keyboard-dark'{ 'dark' }default{ 'text' }}
        $art=[GtaKeyboard.Keyboard]::Generate($profile,$source,$theme)
        $files=@{};$files[$id+'.bin']=$art.pack
        foreach($key in @('face','controls','all')){$files[$id+'-'+$key+'.png']=[Convert]::FromBase64String($art.$key)}
        foreach($name in $files.Keys){$old=$zip.GetEntry($name);if($old){$old.Delete()};$stream=$zip.CreateEntry($name).Open();try{$stream.Write($files[$name],0,$files[$name].Length)}finally{$stream.Dispose()}}
        $lbl=switch($id){'keyboard-auto'{ 'Auto' }'keyboard-icons'{ 'Icons' }'keyboard-vice'{ 'Vice' }'keyboard-dark'{ 'Dark' }default{ 'Text' }}
        $catalog+=@{id=$id;family='Keyboard';label=$lbl;sha256=$art.sha256;iconCount=38}
    }
    $order=@('xbox-white','xbox-outline','xbox-color','xbox-ring','ps-white','ps-outline','ps-color','ps-classic','switch-solid','switch-outline','keyboard-auto','keyboard-pc','keyboard-icons','keyboard-vice','keyboard-dark','keyboard-white')
    $catalog=@($catalog | Sort-Object {[Array]::IndexOf($order,[string]$_.id)})
    $zip.GetEntry('catalog.json').Delete();$writer=[IO.StreamWriter]::new($zip.CreateEntry('catalog.json').Open());try{$writer.Write(($catalog | ConvertTo-Json -Depth 4))}finally{$writer.Dispose()}
    $catalog | ConvertTo-Json -Depth 4 | Set-Content -LiteralPath (Join-Path $PSScriptRoot 'assets\art-catalog.json') -Encoding UTF8
}finally{$zip.Dispose()}
