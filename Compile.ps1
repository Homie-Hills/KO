param([string]$Game,[string]$Source,[string]$Output,[string[]]$ExtraReferences=@())
$ErrorActionPreference = 'Stop'
$tfm = (Get-Content -LiteralPath "$Game\Vintagestory.runtimeconfig.json" -Raw | ConvertFrom-Json).runtimeOptions.tfm
$version = $tfm.Substring(3)
$runtime = dotnet --list-runtimes | ForEach-Object {
    if ($_ -match '^Microsoft.NETCore.App ([0-9.]+) \[(.*)\]$' -and $Matches[1].StartsWith("$version.")) {
        Join-Path $Matches[2] $Matches[1]
    }
} | Select-Object -Last 1
$csc = dotnet --list-sdks | ForEach-Object {
    if ($_ -match '^([0-9.]+) \[(.*)\]$') { Join-Path $Matches[2] "$($Matches[1])\Roslyn\bincore\csc.dll" }
} | Select-Object -Last 1
if (!$csc -or !$runtime) { throw "Install .NET SDK 8 or newer and the game's $tfm runtime" }
$refs = @(Get-ChildItem -LiteralPath $runtime -Filter 'System*.dll' | Where-Object Name -NotMatch '\.Native' | ForEach-Object { "/r:$($_.FullName)" })
$refs += 'VintagestoryAPI.dll','VintagestoryLib.dll','Lib\Newtonsoft.Json.dll','Lib\protobuf-net.dll','Lib\SkiaSharp.dll' | ForEach-Object { "/r:$Game\$_" }
$refs += @($ExtraReferences | ForEach-Object { "/r:$Game\$_" })
$files = @(Get-ChildItem -LiteralPath $Source -Filter '*.cs' | ForEach-Object { $_.FullName })
dotnet $csc /nologo /nowarn:1701 /nostdlib /target:library /optimize+ /deterministic "/out:$Output" $refs $files
if ($LASTEXITCODE) { throw "Compilation of $Output failed" }
