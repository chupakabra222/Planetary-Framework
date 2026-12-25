param([string]$OutputDirectory = "$PSScriptRoot/../artifacts")
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
dotnet build "$root/src/Planetary.RimWorld/Planetary.RimWorld.csproj" -c Release
if ($LASTEXITCODE -ne 0) { throw 'Build failed.' }
$mod = Join-Path $OutputDirectory 'PlanetaryFrameworkDiagnostic'
New-Item -ItemType Directory -Force "$mod/About", "$mod/1.7/Assemblies", "$mod/1.7/Defs" | Out-Null
Copy-Item "$root/docs/diagnostic/About.xml" "$mod/About/About.xml"
Copy-Item "$root/docs/examples/diagnostic-rimworld-def.xml" "$mod/1.7/Defs/Diagnostic.xml"
Copy-Item "$root/docs/diagnostic/TESTING.ru.md" "$mod/TESTING.ru.md"
$assemblies = 'Planetary.Core','Planetary.Numerics','Planetary.Atmosphere','Planetary.Simulation','Planetary.RimWorld'
foreach ($name in $assemblies) {
    Copy-Item "$root/src/Planetary.RimWorld/bin/Release/net10.0/$name.dll" "$mod/1.7/Assemblies/$name.dll"
}
$zip = Join-Path $OutputDirectory 'PlanetaryFrameworkDiagnostic-0.3.2.zip'
Compress-Archive -Path $mod -DestinationPath $zip -Force
Write-Output "Diagnostic package: $zip"
