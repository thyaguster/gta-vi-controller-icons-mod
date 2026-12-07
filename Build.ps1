param([string]$OutDir=(Join-Path $PSScriptRoot 'dist'))
$ErrorActionPreference='Stop'
foreach($name in @('button-icons-dxgi.dll','payload-manifest.json')){if(-not(Test-Path -LiteralPath (Join-Path $PSScriptRoot "payload\$name"))){throw 'Run Build-Native.ps1 first, or use the complete source package with its verified payload.'}}
Add-Type -AssemblyName System.IO.Compression
Add-Type -AssemblyName System.IO.Compression.FileSystem
$OutDir=[IO.Path]::GetFullPath($OutDir)
New-Item -ItemType Directory -Path $OutDir -Force | Out-Null
$compiler=Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$keyboardLibrary=Join-Path $PSScriptRoot 'payload\KeyboardArt.dll'
& $compiler /nologo /target:library /platform:x64 /optimize+ /warnaserror+ /reference:System.Drawing.dll /reference:System.Core.dll /reference:System.IO.Compression.dll /reference:System.IO.Compression.FileSystem.dll "/out:$keyboardLibrary" (Join-Path $PSScriptRoot 'src\KeyboardArt.cs')
if($LASTEXITCODE -ne 0){throw 'Keyboard binding/art generator compilation failed.'}
& powershell.exe -STA -NoProfile -ExecutionPolicy Bypass -File (Join-Path $PSScriptRoot 'Prepare-Keyboards.ps1') -Library $keyboardLibrary
if($LASTEXITCODE -ne 0){throw 'Keyboard preset generation failed.'}
# Windows PowerShell reads UTF-8 scripts reliably when a BOM is present.
foreach($name in @('Configure-Button-Icons.ps1','Run-Larp-With-Icons.ps1')){
    $path=Join-Path $PSScriptRoot $name
    [IO.File]::WriteAllText($path,[IO.File]::ReadAllText($path),[Text.UTF8Encoding]::new($true))
}
$payload=Join-Path $OutDir 'payload.zip'
# The standalone EXE carries corresponding mod source and license notices,
# available in its portable extracted resources as well as the Source ZIP.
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
        foreach($wv in @('WebView2Loader.dll','Microsoft.Web.WebView2.Core.dll','Microsoft.Web.WebView2.WinForms.dll')){[IO.Compression.ZipFileExtensions]::CreateEntryFromFile($zip,(Join-Path $PSScriptRoot "payload\webview2\$wv"),$wv) | Out-Null}
    }finally{$zip.Dispose()}
}finally{$stream.Dispose()}
$compiler=Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if(-not(Test-Path -LiteralPath $compiler)){throw 'Windows .NET Framework C# compiler not found.'}
$output=Join-Path $OutDir 'GTA_VI_Button_Icons_Installer.exe'
$iconArg=if(Test-Path -LiteralPath (Join-Path $PSScriptRoot 'installer-resources\app.ico')){"/win32icon:$(Join-Path $PSScriptRoot 'installer-resources\app.ico')"}else{$null}
$cscArgs=@('/nologo','/codepage:65001','/target:winexe','/platform:x64','/optimize+','/warn:4','/warnaserror+',"/out:$output","/win32manifest:$(Join-Path $PSScriptRoot 'src\app.manifest')")
if($iconArg){$cscArgs+=$iconArg}
$cscArgs+=@('/reference:System.Windows.Forms.dll','/reference:System.Drawing.dll','/reference:System.Core.dll','/reference:System.Web.Extensions.dll','/reference:System.IO.Compression.dll','/reference:System.IO.Compression.FileSystem.dll',"/resource:$payload,payload.zip","/reference:$(Join-Path $PSScriptRoot 'payload\webview2\Microsoft.Web.WebView2.Core.dll')","/reference:$(Join-Path $PSScriptRoot 'payload\webview2\Microsoft.Web.WebView2.WinForms.dll')",(Join-Path $PSScriptRoot 'src\Installer.cs'),(Join-Path $PSScriptRoot 'src\IconsForm.cs'),(Join-Path $PSScriptRoot 'src\WebViewForm.cs'),(Join-Path $PSScriptRoot 'src\BindingsEditor.cs'),(Join-Path $PSScriptRoot 'src\AssemblyInfo.cs'))
& $compiler @cscArgs
if($LASTEXITCODE -ne 0){throw 'Installer compilation failed.'}
Get-Item -LiteralPath $output | Select-Object FullName,Length
