param([string]$OutDir=(Join-Path $PSScriptRoot 'payload'),[string]$TargetDir=(Join-Path $PSScriptRoot 'native-target'))
$ErrorActionPreference='Stop'
$vswhere=Join-Path ${env:ProgramFiles(x86)} 'Microsoft Visual Studio\Installer\vswhere.exe'
$vs=& $vswhere -latest -products '*' -requires Microsoft.VisualStudio.Component.VC.Tools.x86.x64 -property installationPath
if(-not $vs){throw 'Visual Studio C++ Build Tools are required to rebuild the native mod.'}
& (Join-Path $vs 'Common7\Tools\Launch-VsDevShell.ps1') -Arch amd64 -HostArch amd64 -SkipAutomaticLocation
$env:CARGO_TARGET_DIR=[IO.Path]::GetFullPath($TargetDir)
New-Item -ItemType Directory -Force -Path (Join-Path $PSScriptRoot 'tests') | Out-Null
$env:BUTTON_ICONS_SYNTHETIC_FIXTURE=Join-Path $PSScriptRoot 'tests\synthetic-icons.gfx'
$env:BUTTON_ICONS_PACK_FIXTURE=Join-Path $PSScriptRoot 'tests\pack-fixture.bin'
Push-Location (Join-Path $PSScriptRoot 'native')
try{
    if(-not(Test-Path Cargo.lock)){& cargo.exe generate-lockfile --offline;if($LASTEXITCODE -ne 0){throw 'Cannot resolve cached dependencies.'}}
    & cargo.exe test --locked --offline --release --target x86_64-pc-windows-msvc -- --test-threads=1
    if($LASTEXITCODE -ne 0){throw 'Native icon-mod tests failed.'}
    & cargo.exe build --locked --offline --release --target x86_64-pc-windows-msvc
    if($LASTEXITCODE -ne 0){throw 'Native icon-mod build failed.'}
}finally{Pop-Location}
New-Item -ItemType Directory -Force -Path $OutDir | Out-Null
Copy-Item -LiteralPath (Join-Path $env:CARGO_TARGET_DIR 'x86_64-pc-windows-msvc\release\dxgi.dll') -Destination (Join-Path $OutDir 'button-icons-dxgi.dll')
@{version='0.3.0';sha256=(Get-FileHash -LiteralPath (Join-Path $OutDir 'button-icons-dxgi.dll')).Hash} | ConvertTo-Json | Set-Content -LiteralPath (Join-Path $OutDir 'payload-manifest.json') -Encoding UTF8
Get-FileHash -LiteralPath (Join-Path $OutDir 'button-icons-dxgi.dll')
# Test-only backend checks proxy chaining and optional Menyoo API forwarding.
$fixture=Join-Path $env:CARGO_TARGET_DIR 'chain-fixture.dll'
& cl.exe /nologo /LD /O2 (Join-Path $PSScriptRoot 'src\ChainFixture.c') "/Fo:$env:CARGO_TARGET_DIR\chain-fixture.obj" /link "/OUT:$fixture" "/IMPLIB:$env:CARGO_TARGET_DIR\chain-fixture.lib"
if($LASTEXITCODE -ne 0){throw 'DXGI chain test fixture failed to build.'}
Copy-Item -LiteralPath $fixture -Destination (Join-Path $PSScriptRoot 'tests\chain-fixture.dll')
