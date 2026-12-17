# Builds the setup: dotnet publish + Inno Setup 7 (ISCC).
# Output: installer\Output\ScriptWorkbench-<Version>-Setup.exe
$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot
[xml]$proj = Get-Content "$root\src\ScriptWorkbench\ScriptWorkbench.csproj"
$version = ($proj.Project.PropertyGroup | Where-Object { $_.Version } | Select-Object -First 1).Version

$publish = Join-Path $root 'publish'
if (Test-Path $publish) { Remove-Item $publish -Recurse -Force }
dotnet publish "$root\src\ScriptWorkbench\ScriptWorkbench.csproj" -c Release -r win-x64 --self-contained false -o $publish
if ($LASTEXITCODE) { throw 'dotnet publish failed' }

$iscc = $null
foreach ($key in 'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\Inno Setup 7_is1',
                 'HKCU:\SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\Inno Setup 7_is1') {
    if (Test-Path $key) { $iscc = Join-Path (Get-ItemProperty $key).InstallLocation 'ISCC.exe'; break }
}
if (-not $iscc -or -not (Test-Path $iscc)) { throw 'Inno Setup 7 (ISCC.exe) not found' }

& $iscc "/DAppVersion=$version" "/DPublishDir=$publish" "$root\installer\ScriptWorkbench.iss"
if ($LASTEXITCODE) { throw 'ISCC failed' }
