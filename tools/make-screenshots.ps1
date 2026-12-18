# Renders the README screenshots into assets\screenshots.
# Needs Inno Setup 7 (for the sample program files and the debugger scene) and the .NET 10 SDK.
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent

$key = 'SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\Inno Setup 7_is1'
$inno = $null
foreach ($hive in 'HKLM:', 'HKCU:') {
    $k = Get-ItemProperty "$hive\$key" -ErrorAction SilentlyContinue
    if ($k) { $inno = $k.InstallLocation; break }
}
if (-not $inno) { throw 'Inno Setup 7 was not found.' }

# Work on a copy of the demo script, with sample program files from the Inno Setup examples
$work = Join-Path ([IO.Path]::GetTempPath()) 'ScriptWorkbench-screenshots\HarborNotes'
if (Test-Path $work) { Remove-Item $work -Recurse -Force }
New-Item -ItemType Directory -Force (Join-Path $work 'bin') | Out-Null
Copy-Item (Join-Path $root 'samples\HarborNotes\*') $work -Recurse
Copy-Item (Join-Path $inno 'Examples\MyProg-x64.exe') (Join-Path $work 'bin\HarborNotes.exe')
Copy-Item (Join-Path $inno 'Examples\MyDll-x64.dll') (Join-Path $work 'bin\HarborSync.dll')

dotnet build (Join-Path $root 'src\ScriptWorkbench') -c Release -v q -nologo
if ($LASTEXITCODE -ne 0) { throw 'Build failed.' }

$out = Join-Path $root 'assets\screenshots'
$exe = Join-Path $root 'src\ScriptWorkbench\bin\Release\net10.0-windows\ScriptWorkbench.exe'
$p = Start-Process $exe -ArgumentList '-screenshots', "`"$work\HarborNotes.iss`"", "`"$out`"" -PassThru -Wait
if ($p.ExitCode -ne 0) { throw "Screenshot run failed (exit code $($p.ExitCode))." }
Get-ChildItem $out -Filter *.png | Select-Object Name, Length
