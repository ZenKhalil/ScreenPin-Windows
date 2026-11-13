$ErrorActionPreference = 'Stop'
$compiler = Join-Path ([Environment]::GetFolderPath('Windows')) 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (!(Test-Path -LiteralPath $compiler)) {
    $compiler = Join-Path ([Environment]::GetFolderPath('Windows')) 'Microsoft.NET\Framework\v4.0.30319\csc.exe'
}
Push-Location -LiteralPath $PSScriptRoot
try {
    & $compiler /nologo /target:winexe /platform:anycpu /optimize+ /warnaserror+ /win32manifest:app.manifest /win32icon:ScreenPin.ico /out:ScreenPin.exe /reference:System.dll /reference:System.Core.dll /reference:System.Drawing.dll /reference:System.Windows.Forms.dll /reference:System.Xml.dll Program.cs MainForm.cs Studio.cs RegionMap.cs ShapeEditor.cs ShapeGeometry.cs Capture.cs Settings.cs Shortcuts.cs
    if ($LASTEXITCODE -ne 0) { throw 'ScreenPin compilation failed.' }
} finally {
    Pop-Location
}
