$ErrorActionPreference = 'Stop'
$compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (-not (Test-Path -LiteralPath $compiler)) { $compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework\v4.0.30319\csc.exe' }
if (-not (Test-Path -LiteralPath $compiler)) { throw '.NET Framework 4 compiler not found.' }
Push-Location $PSScriptRoot
try {
    if (-not (Test-Path -LiteralPath 'app.ico')) {
        Add-Type -AssemblyName System.Drawing
        $bitmap = New-Object System.Drawing.Bitmap 32,32
        $graphics = [System.Drawing.Graphics]::FromImage($bitmap)
        $graphics.Clear([System.Drawing.Color]::Transparent)
        $blue = New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::FromArgb(36,99,235))
        $graphics.FillRectangle($blue,2,2,28,28)
        $graphics.FillRectangle([System.Drawing.Brushes]::White,14,6,4,12)
        $points = [System.Drawing.Point[]]@([System.Drawing.Point]::new(8,14),[System.Drawing.Point]::new(24,14),[System.Drawing.Point]::new(16,23))
        $graphics.FillPolygon([System.Drawing.Brushes]::White,$points)
        $graphics.FillRectangle([System.Drawing.Brushes]::White,7,25,18,2)
        $icon = [System.Drawing.Icon]::FromHandle($bitmap.GetHicon())
        $file = [System.IO.File]::Create((Join-Path $PSScriptRoot 'app.ico'))
        try { $icon.Save($file) } finally { $file.Dispose(); $icon.Dispose(); $graphics.Dispose(); $blue.Dispose(); $bitmap.Dispose() }
    }
    $resources = @(Get-ChildItem -LiteralPath 'languages' -Filter '*.json' | ForEach-Object { '/resource:' + $_.FullName + ',lang.' + $_.Name })
    $sources = @(Get-ChildItem -LiteralPath 'src' -Filter '*.cs' | ForEach-Object { $_.FullName })
    & $compiler /nologo /target:winexe /platform:anycpu /optimize+ /debug- /warnaserror+ /utf8output /out:MinimizeToTray.Clean.exe /win32manifest:app.manifest /win32icon:app.ico /reference:System.Windows.Forms.dll /reference:System.Drawing.dll /reference:System.Web.Extensions.dll $resources $sources
    if ($LASTEXITCODE -ne 0) { throw 'Compilation failed.' }
    Get-FileHash -LiteralPath 'MinimizeToTray.Clean.exe' -Algorithm SHA256 | Format-List
} finally { Pop-Location }
