$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$framework = if ([Environment]::Is64BitOperatingSystem) { 'Framework64' } else { 'Framework' }
$compiler = Join-Path $env:WINDIR "Microsoft.NET\$framework\v4.0.30319\csc.exe"
$bin = New-Item -ItemType Directory -Path (Join-Path $root 'bin') -Force
$program = Join-Path $bin.FullName 'RegressionTests.exe'
$sources = @(Get-ChildItem -LiteralPath $root -Filter '*.cs' -File | Select-Object -ExpandProperty FullName)
& $compiler /nologo /warnaserror+ /main:RegressionTests "/out:$program" /r:System.Drawing.dll /r:System.Windows.Forms.dll $sources (Join-Path $PSScriptRoot 'RegressionTests.cs')
if ($LASTEXITCODE -ne 0) { throw 'Test compilation failed.' }
& $program
if ($LASTEXITCODE -ne 0) { throw 'Regression checks failed.' }
