param([string]$WorkRoot=(Join-Path $PSScriptRoot 'native-smoke'))
$ErrorActionPreference='Stop'
New-Item -ItemType Directory -Force -Path $WorkRoot | Out-Null
$exe=Join-Path ([IO.Path]::GetFullPath($WorkRoot)) 'NativeSmoke.exe'
& "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo /target:exe /platform:x64 "/out:$exe" (Join-Path $PSScriptRoot 'src\NativeSmoke.cs')
if($LASTEXITCODE -ne 0){throw 'Smoke harness failed to compile.'}
foreach($style in @('PlayStation','Keyboard','Xbox')){
    $folder=Join-Path ([IO.Path]::GetFullPath($WorkRoot)) ($style+'-'+[guid]::NewGuid().ToString('N'))
    New-Item -ItemType Directory -Path $folder | Out-Null
    Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'payload\button-icons-dxgi.dll') -Destination (Join-Path $folder 'dxgi.dll')
    if($style -eq 'PlayStation'){Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'tests\chain-fixture.dll') -Destination (Join-Path $folder 'button-icons-chain.dll')}
    & $exe $folder $style (Join-Path $PSScriptRoot 'tests\synthetic-icons.gfx')
    if($LASTEXITCODE -ne 0){throw "Native $style smoke test failed."}
}
Add-Type -AssemblyName System.IO.Compression.FileSystem
$zip=[IO.Compression.ZipFile]::OpenRead((Join-Path $PSScriptRoot 'assets\art-packs.zip'))
try{
    foreach($entry in $zip.Entries | Where-Object {$_.Name -like '*.bin'}){
        $folder=Join-Path ([IO.Path]::GetFullPath($WorkRoot)) ($entry.Name+'-'+[guid]::NewGuid().ToString('N'))
        New-Item -ItemType Directory -Path $folder | Out-Null
        Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'payload\button-icons-dxgi.dll') -Destination (Join-Path $folder 'dxgi.dll')
        [IO.Compression.ZipFileExtensions]::ExtractToFile($entry,(Join-Path $folder 'larp-button-icons.art'))
        & $exe $folder Pack (Join-Path $PSScriptRoot 'tests\synthetic-icons.gfx')
        if($LASTEXITCODE -ne 0){throw "Native $($entry.Name) artwork test failed."}
    }
}finally{$zip.Dispose()}
