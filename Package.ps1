param([Parameter(Mandatory=$true)][string]$BuildDir,[Parameter(Mandatory=$true)][string]$OutDir)
$ErrorActionPreference='Stop'
Add-Type -AssemblyName System.IO.Compression.FileSystem
$OutDir=[IO.Path]::GetFullPath($OutDir);$name='GTA-VI-Controller-Icons-v0.8.10'
$portable=Join-Path $OutDir ($name+'-Windows-x64');$source=Join-Path $OutDir ($name+'-Source')
if((Test-Path -LiteralPath $portable) -or (Test-Path -LiteralPath $source)){throw 'Choose a fresh package output folder.'}
New-Item -ItemType Directory -Force -Path $portable,$source | Out-Null
$files=@('Prepare-Art.py','Prepare-Keyboards.ps1','Test-Keyboards.ps1','Test-NativeBindings.ps1','Test-DarnerBindings.ps1','Start-From-Source.ps1','README.md','LICENSE','COPYING-GPL-3.0.txt','THIRD-PARTY-NOTICES.md','Build.ps1','Build-Native.ps1','Collect-Dependency-Licenses.ps1','Test.ps1','Test-Native.ps1','Package.ps1','Configure-Button-Icons.ps1','Run-Larp-With-Icons.ps1','Install-Button-Icons.cmd','installer-resources\app.ico','src\Installer.csproj','src\KeyboardArt.csproj','src\Installer.cs','src\Backend.cs','src\IconsForm.cs','src\WebViewForm.cs','src\BindingsEditor.cs','src\KeyboardArt.cs','src\AssemblyInfo.cs','src\app.manifest','src\NativeSmoke.cs','src\ChainFixture.c','src\ui.html','native\Cargo.toml','native\Cargo.lock','payload\KeyboardArt.dll','payload\button-icons-dxgi.dll','payload\payload-manifest.json','tests\pack-fixture.bin','tests\synthetic-icons.gfx','tests\chain-fixture.dll')
foreach($dir in @('native\src','dependency-licenses','assets','payload\webview2')){
    $files+=@(Get-ChildItem -LiteralPath (Join-Path $PSScriptRoot $dir) -File -Recurse | ForEach-Object {$_.FullName.Substring($PSScriptRoot.Length+1)})
}
$hashes=[ordered]@{}
foreach($name2 in $files){
    foreach($folder in @($source,$portable)){
        $target=Join-Path $folder $name2;New-Item -ItemType Directory -Force -Path (Split-Path -Parent $target) | Out-Null
        Copy-Item -LiteralPath (Join-Path $PSScriptRoot $name2) -Destination $target
    }
    $hashes[$name2]=(Get-FileHash -LiteralPath (Join-Path $source $name2)).Hash
}
$exe=Join-Path $BuildDir 'GTA_VI_Button_Icons_Installer.exe';Copy-Item -LiteralPath $exe -Destination $portable
$info=@{product='GTA VI Controller Icons Mod';version='0.8.10';platform='Windows x64';installerSha256=(Get-FileHash -LiteralPath $exe).Hash;nativeDllSha256=(Get-FileHash -LiteralPath (Join-Path $PSScriptRoot 'payload\button-icons-dxgi.dll')).Hash;sourceFiles=$hashes;upstreamSource='https://github.com/gamingwithhomie/larp';upstreamRevision='459db1396fe1703265add4bccf81753bbd016c0c';requiresNativeLarpPrompts=$false;actualArtworkReplacement=$true;engineIncluded=$false;gameAssetsIncluded=$false;darnerSupported=$true;nativeUnitTests=86;installerFixtureChecks=23;syntheticStyleSmokeTests=15;keyboardBindingChecks=8;pcInputInGameTested=$false;bindingsGenerationTested=$true;livePromptRenderingTested=$false;rendererPreviouslyVerifiedInGame=$true;liveVerification='Shared renderer verified with Larp; Darner engine detection, bindings.ini parsing, editor and launch plan verified automatically'}
foreach($folder in @($portable,$source)){$info | ConvertTo-Json -Depth 7 | Set-Content -LiteralPath (Join-Path $folder 'BUILD-INFO.json') -Encoding UTF8}
$portableZip=Join-Path $OutDir ($name+'-Windows-x64.zip');$sourceZip=Join-Path $OutDir ($name+'-Source.zip')
[IO.Compression.ZipFile]::CreateFromDirectory($portable,$portableZip,[IO.Compression.CompressionLevel]::Optimal,$true)
[IO.Compression.ZipFile]::CreateFromDirectory($source,$sourceZip,[IO.Compression.CompressionLevel]::Optimal,$true)
Copy-Item -LiteralPath $exe -Destination (Join-Path $OutDir 'GTA_VI_Button_Icons_Installer.exe')
$sums=foreach($path in @((Join-Path $OutDir 'GTA_VI_Button_Icons_Installer.exe'),$portableZip,$sourceZip)){(Get-FileHash -LiteralPath $path).Hash.ToLowerInvariant()+'  '+(Split-Path -Leaf $path)}
$sums | Set-Content -LiteralPath (Join-Path $OutDir 'SHA256SUMS.txt') -Encoding ASCII
@{installer=(Join-Path $OutDir 'GTA_VI_Button_Icons_Installer.exe');portableFolder=$portable;portableZip=$portableZip;sourceZip=$sourceZip} | ConvertTo-Json