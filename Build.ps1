param([string]$OutDir=(Join-Path $PSScriptRoot 'dist'))
$ErrorActionPreference='Stop'
foreach($name in @('button-icons-dxgi.dll','payload-manifest.json')){if(-not(Test-Path -LiteralPath (Join-Path $PSScriptRoot "payload\$name"))){throw 'Run Build-Native.ps1 first, or use the complete source package with its verified payload.'}}
Add-Type -AssemblyName System.IO.Compression
Add-Type -AssemblyName System.IO.Compression.FileSystem
$OutDir=[IO.Path]::GetFullPath($OutDir)
New-Item -ItemType Directory -Path $OutDir -Force | Out-Null

$dotnet=Get-Command dotnet -ErrorAction SilentlyContinue
if(-not $dotnet){throw '.NET SDK (dotnet) is required to build from source.'}

# 1. Build KeyboardArt.dll via SDK-style .csproj
$kbOut=Join-Path $OutDir 'obj-kb'
& dotnet build (Join-Path $PSScriptRoot 'src\KeyboardArt.csproj') -c Release -o $kbOut --nologo -v minimal -p:NuGetAudit=false
if($LASTEXITCODE -ne 0){throw 'Keyboard binding/art generator compilation failed.'}
$keyboardLibrary=Join-Path $PSScriptRoot 'payload\KeyboardArt.dll'
Copy-Item -LiteralPath (Join-Path $kbOut 'KeyboardArt.dll') -Destination $keyboardLibrary -Force

# 2. Generate keyboard presets into assets/art-packs.zip
& powershell.exe -STA -NoProfile -ExecutionPolicy Bypass -File (Join-Path $PSScriptRoot 'Prepare-Keyboards.ps1') -Library $keyboardLibrary
if($LASTEXITCODE -ne 0){throw 'Keyboard preset generation failed.'}

# 3. Restore WebView2 NuGet package via Installer.csproj and copy its signed DLLs into payload\webview2
& dotnet restore (Join-Path $PSScriptRoot 'src\Installer.csproj') --nologo -v minimal -p:NuGetAudit=false --ignore-failed-sources
if($LASTEXITCODE -ne 0){throw 'Installer NuGet restore failed.'}
$nugetRoot=if($env:NUGET_PACKAGES){$env:NUGET_PACKAGES}else{Join-Path $env:USERPROFILE '.nuget\packages'}
$wvPkg=Join-Path $nugetRoot 'microsoft.web.webview2\1.0.2903.40'
$wvDir=Join-Path $PSScriptRoot 'payload\webview2'
New-Item -ItemType Directory -Path $wvDir -Force | Out-Null
Copy-Item -LiteralPath (Join-Path $wvPkg 'runtimes\win-x64\native\WebView2Loader.dll') -Destination (Join-Path $wvDir 'WebView2Loader.dll') -Force
Copy-Item -LiteralPath (Join-Path $wvPkg 'lib\net462\Microsoft.Web.WebView2.Core.dll') -Destination (Join-Path $wvDir 'Microsoft.Web.WebView2.Core.dll') -Force
Copy-Item -LiteralPath (Join-Path $wvPkg 'lib\net462\Microsoft.Web.WebView2.WinForms.dll') -Destination (Join-Path $wvDir 'Microsoft.Web.WebView2.WinForms.dll') -Force

# Windows PowerShell reads UTF-8 scripts reliably when a BOM is present.
foreach($name in @('Configure-Button-Icons.ps1','Run-Larp-With-Icons.ps1')){
    $path=Join-Path $PSScriptRoot $name
    [IO.File]::WriteAllText($path,[IO.File]::ReadAllText($path),[Text.UTF8Encoding]::new($true))
}

# 4. Pack payload.zip (embedded resource for standalone EXE)
$payload=Join-Path $OutDir 'payload.zip'
$sourceZip=Join-Path $OutDir 'native-source.zip'
if(Test-Path -LiteralPath $sourceZip){Remove-Item -LiteralPath $sourceZip}
$sourceStream=[IO.File]::Create($sourceZip)
try{
    $archive=[IO.Compression.ZipArchive]::new($sourceStream,[IO.Compression.ZipArchiveMode]::Create,$true)
    try{
        $sourceNames=@('native\Cargo.toml','native\Cargo.lock','Build-Native.ps1','COPYING-GPL-3.0.txt','THIRD-PARTY-NOTICES.md','src\ChainFixture.c','tests\pack-fixture.bin')
        $sourceNames+=@(Get-ChildItem -LiteralPath (Join-Path $PSScriptRoot 'native\src') -File -Recurse | ForEach-Object {$_.FullName.Substring($PSScriptRoot.Length+1)})
        $sourceNames+=@(Get-ChildItem -LiteralPath (Join-Path $PSScriptRoot 'dependency-licenses') -File -Recurse | ForEach-Object {$_.FullName.Substring($PSScriptRoot.Length+1)})
        foreach($name in $sourceNames){[IO.Compression.ZipFileExtensions]::CreateEntryFromFile($archive,(Join-Path $PSScriptRoot $name),$name.Replace('\','/')) | Out-Null}
    }finally{$archive.Dispose()}
}finally{$sourceStream.Dispose()}

$stream=[IO.File]::Create($payload)
try{
    $zip=[IO.Compression.ZipArchive]::new($stream,[IO.Compression.ZipArchiveMode]::Create,$true)
    try{
        foreach($name in @('Configure-Button-Icons.ps1','Run-Larp-With-Icons.ps1','README.md','COPYING-GPL-3.0.txt','THIRD-PARTY-NOTICES.md')){[IO.Compression.ZipFileExtensions]::CreateEntryFromFile($zip,(Join-Path $PSScriptRoot $name),$name) | Out-Null}
        foreach($name in @('button-icons-dxgi.dll','payload-manifest.json','KeyboardArt.dll')){[IO.Compression.ZipFileExtensions]::CreateEntryFromFile($zip,(Join-Path $PSScriptRoot "payload\$name"),$name) | Out-Null}
        [IO.Compression.ZipFileExtensions]::CreateEntryFromFile($zip,(Join-Path $PSScriptRoot 'assets\art-packs.zip'),'art-packs.zip') | Out-Null
        [IO.Compression.ZipFileExtensions]::CreateEntryFromFile($zip,(Join-Path $PSScriptRoot 'assets\kenney-input-prompts.zip'),'keyboard-source.zip') | Out-Null
        [IO.Compression.ZipFileExtensions]::CreateEntryFromFile($zip,$sourceZip,'native-source.zip') | Out-Null
        [IO.Compression.ZipFileExtensions]::CreateEntryFromFile($zip,(Join-Path $PSScriptRoot 'src\ui.html'),'ui.html') | Out-Null
        foreach($wv in @('WebView2Loader.dll','Microsoft.Web.WebView2.Core.dll','Microsoft.Web.WebView2.WinForms.dll')){[IO.Compression.ZipFileExtensions]::CreateEntryFromFile($zip,(Join-Path $wvDir $wv),$wv) | Out-Null}
    }finally{$zip.Dispose()}
}finally{$stream.Dispose()}

# 5. Build GTA_VI_Button_Icons_Installer.exe via SDK-style .csproj (modern Roslyn compiler)
$instOut=Join-Path $OutDir 'obj-installer'
& dotnet build (Join-Path $PSScriptRoot 'src\Installer.csproj') -c Release -o $instOut --no-restore "/p:PayloadZipPath=$payload" --nologo -v minimal -p:NuGetAudit=false
if($LASTEXITCODE -ne 0){throw 'Installer compilation failed.'}
$output=Join-Path $OutDir 'GTA_VI_Button_Icons_Installer.exe'
Copy-Item -LiteralPath (Join-Path $instOut 'GTA_VI_Button_Icons_Installer.exe') -Destination $output -Force
Remove-Item -LiteralPath $kbOut,$instOut,$payload,$sourceZip -Recurse -Force -ErrorAction SilentlyContinue
Get-Item -LiteralPath $output | Select-Object FullName,Length
