param([string]$RegistrySourcePath=(Join-Path $env:CARGO_HOME 'registry\src'))
$ErrorActionPreference='Stop'
$target=Join-Path $PSScriptRoot 'dependency-licenses';New-Item -ItemType Directory -Force -Path $target | Out-Null
$lock=[IO.File]::ReadAllText((Join-Path $PSScriptRoot 'native\Cargo.lock'))
foreach($block in ($lock -split '\[\[package\]\]')){
    if($block -notmatch '(?m)^source = "registry\+'){continue}
    $name=[regex]::Match($block,'(?m)^name = "([^"]+)"').Groups[1].Value
    $version=[regex]::Match($block,'(?m)^version = "([^"]+)"').Groups[1].Value
    $found=@(Get-ChildItem -LiteralPath $RegistrySourcePath -Directory | ForEach-Object {Join-Path $_.FullName "$name-$version"} | Where-Object {Test-Path -LiteralPath $_ -PathType Container})
    if($found.Count -eq 0){throw "Cached dependency source missing: $name-$version"}
    $licenses=@(Get-ChildItem -LiteralPath $found[0] -File | Where-Object {$_.Name -match '^(LICENSE|COPYING|COPYRIGHT|NOTICE)'})
    if(-not $licenses.Count){
        # valuable's published crate omits its workspace LICENSE. Its exact
        # revision's MIT notice is retained with this source package.
        if($name -eq 'valuable' -and $version -eq '0.1.1' -and (Test-Path -LiteralPath (Join-Path $target 'valuable-0.1.1\LICENSE'))){continue}
        throw "No license files found for $name-$version"
    }
    $dir=Join-Path $target "$name-$version";New-Item -ItemType Directory -Force -Path $dir | Out-Null
    foreach($file in $licenses){Copy-Item -LiteralPath $file.FullName -Destination $dir}
}
Get-ChildItem -LiteralPath $target -Directory | Select-Object -ExpandProperty Name
