<#
.SYNOPSIS
  Publishes samples/MiSmoke with NativeAOT, fails on any warning, then runs the result.

.DESCRIPTION
  This is the aot.publish-check gate. IsAotCompatible on the library only analyzes; the publish is
  what runs ILC over the whole program. Run it from the repository root. It needs the Visual Studio
  C++ tools; NativeAOT finds the linker through vswhere.exe, so the Installer folder is put on PATH.
#>
[CmdletBinding()]
param(
    [string]$Output = (Join-Path ([System.IO.Path]::GetTempPath()) 'cimsharp-aot-publish')
)
$ErrorActionPreference = 'Stop'

$installer = Join-Path ${env:ProgramFiles(x86)} 'Microsoft Visual Studio\Installer'
if (Test-Path $installer) { $env:PATH = "$installer;$env:PATH" }

if (Test-Path $Output) { Remove-Item -Recurse -Force $Output }
$log = & dotnet publish samples/MiSmoke -c Release -r win-x64 -o $Output -nologo -p:TreatWarningsAsErrors=true 2>&1
$code = $LASTEXITCODE
$log | ForEach-Object { "$_" } | Write-Host
if ($code -ne 0) { throw "dotnet publish failed with exit code $code" }
$warnings = @($log | ForEach-Object { "$_" } | Where-Object { $_ -match '\bwarning\b\s*(IL|CA|CS|RS|NU|SYSLIB)\w*' })
if ($warnings.Count -gt 0) { throw "publish reported $($warnings.Count) warning(s)" }

$exe = Join-Path $Output 'MiSmoke.exe'
if (-not (Test-Path $exe)) { throw "missing $exe" }
$run = & $exe
if ($LASTEXITCODE -ne 0) { throw "MiSmoke exited with $LASTEXITCODE" }
if (-not ($run -contains 'NativeAOT: True')) { throw "MiSmoke did not report running as NativeAOT" }
Write-Host "aot.publish-check: ok"
